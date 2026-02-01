using SixLabors.Fonts;
// --- IMAGESHARP KNIHOVNY ---
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.Drawing;
using SixLabors.ImageSharp.Drawing.Processing;
using SixLabors.ImageSharp.Formats.Gif;
using SixLabors.ImageSharp.PixelFormats;
using SixLabors.ImageSharp.Processing;
using System.Text;
using System.Text.Json;
// --- ALIASY PRO ŘEŠENÍ KONFLIKTŮ S MAUI ---
using ISColor = SixLabors.ImageSharp.Color;
using ISFont = SixLabors.Fonts.Font;
using ISPoint = SixLabors.ImageSharp.Point;
using ISPointF = SixLabors.ImageSharp.PointF;

namespace TramvajTracker;

public partial class SettingsPage : ContentPage
{
    private static int _cisloReportuRelace = 1;
    private List<Jizda> _nacteneJizdy = new List<Jizda>();

    public SettingsPage()
    {
        InitializeComponent();
    }

    protected override void OnAppearing()
    {
        base.OnAppearing();
        NacistSeznamJizd();
    }

    private async void NacistSeznamJizd()
    {
        string path = System.IO.Path.Combine(FileSystem.AppDataDirectory, "historie_jizd.json");
        if (File.Exists(path))
        {
            try
            {
                var lines = await File.ReadAllLinesAsync(path);
                _nacteneJizdy.Clear();
                PickerJizdy.Items.Clear();

                foreach (var line in lines)
                {
                    if (!string.IsNullOrWhiteSpace(line))
                    {
                        var j = JsonSerializer.Deserialize<Jizda>(line);
                        if (j != null)
                        {
                            _nacteneJizdy.Add(j);
                            PickerJizdy.Items.Add($"{j.Linka} ({j.Datum:dd.MM. HH:mm})");
                        }
                    }
                }
            }
            catch { }
        }
    }

    // =================================================================================
    // EXPORT CSV
    // =================================================================================

    private async void OnExportCSVClicked(object sender, EventArgs e)
    {
        var sb = new StringBuilder();
        sb.AppendLine("Datum;Cas;Linka;Vuz;Zastavka;CelkemPasazeru;Stojicich;Poznamka");

        foreach (var jizda in _nacteneJizdy)
        {
            foreach (var z in jizda.Zastavky)
            {
                int sedici = z.ObsazenaSedadla.Count(s => s.Stav != StavSedadla.Prazdne);
                int celkem = z.PocetStojicich + sedici;
                sb.AppendLine($"{jizda.Datum:dd.MM.yyyy};{z.Cas:HH:mm};{jizda.Linka};{jizda.Vuz};{z.NazevZastavky};{celkem};{z.PocetStojicich};{z.Poznamka}");
            }
        }

        string fileName = $"Export_Data_{DateTime.Now:yyyyMMdd_HHmm}.csv";
        string path = System.IO.Path.Combine(FileSystem.CacheDirectory, fileName);

        await File.WriteAllTextAsync(path, sb.ToString(), Encoding.UTF8);
        await Share.RequestAsync(new ShareFileRequest { Title = "Export do Excelu", File = new ShareFile(path) });
    }

    // =================================================================================
    // GENERÁTOR GIFU
    // =================================================================================
    private async void OnGenerovatGifClicked(object sender, EventArgs e)
    {
        if (PickerJizdy.SelectedIndex == -1) { await DisplayAlert("Chyba", "Vyber jízdu.", "OK"); return; }

        var btn = (Button)sender;
        string originalText = btn.Text;
        btn.Text = "GENERUJI...";
        btn.IsEnabled = false;

        var jizda = _nacteneJizdy[PickerJizdy.SelectedIndex];
        var config = await NacistConfigVozu(jizda.Vuz);

        if (config == null)
        {
            await DisplayAlert("Chyba", "Nenalezen konfigurační soubor vozu.", "OK");
            btn.Text = originalText;
            btn.IsEnabled = true;
            return;
        }

        try
        {
            string path = "";

            await Task.Run(async () =>
            {
                var mapaNazvu = VygenerovatMapuNazvu(config);
                var mapaZon = VygenerovatMapuZon(config);

                var mapaDveri = new Dictionary<string, string>();
                char oznaceniDveri = 'α';
                int tempIdx = 0;
                for (int r = 0; r < config.PocetRad; r++)
                {
                    for (int s = 0; s < config.PocetSloupcu; s++)
                    {
                        if (tempIdx < config.MapaData.Count)
                        {
                            int k = config.MapaData[tempIdx++];
                            if (k == 9)
                            {
                                string nazev = null;
                                if (mapaDveri.ContainsKey($"{r},{s - 1}")) nazev = mapaDveri[$"{r},{s - 1}"];
                                else if (mapaDveri.ContainsKey($"{r - 1},{s}")) nazev = mapaDveri[$"{r - 1},{s}"];

                                if (nazev == null) { nazev = oznaceniDveri.ToString(); oznaceniDveri++; }
                                mapaDveri[$"{r},{s}"] = nazev;
                            }
                        }
                    }
                }

                int cellW = 40;
                int cellH = 40;
                int headerHeight = 60;
                int width = config.PocetSloupcu * cellW;
                int height = (config.PocetRad * cellH) + headerHeight;

                ISFont fontCas = null;
                ISFont fontPopisky = null;
                try
                {
                    var fonts = SystemFonts.Collection;
                    FontFamily family;
                    if (!fonts.TryGet("Roboto", out family) && !fonts.TryGet("Arial", out family))
                        family = fonts.Families.FirstOrDefault();

                    if (family != default)
                    {
                        fontCas = family.CreateFont(20, FontStyle.Bold);
                        fontPopisky = family.CreateFont(11, FontStyle.Bold);
                    }
                }
                catch { }

                using (var gif = new SixLabors.ImageSharp.Image<Rgba32>(width, height))
                {
                    var gifMeta = gif.Metadata.GetGifMetadata();
                    gifMeta.RepeatCount = 0;

                    for (int i = 0; i < jizda.Zastavky.Count; i++)
                    {
                        var z = jizda.Zastavky[i];

                        using (var frame = new SixLabors.ImageSharp.Image<Rgba32>(width, height))
                        {
                            frame.Mutate(ctx =>
                            {
                                ctx.Fill(ISColor.White);

                                int idx = 0;
                                for (int r = 0; r < config.PocetRad; r++)
                                {
                                    for (int s = 0; s < config.PocetSloupcu; s++)
                                    {
                                        int kod = (idx < config.MapaData.Count) ? config.MapaData[idx] : 0;
                                        idx++;

                                        var rect = new RectangleF(s * cellW, r * cellH + headerHeight, cellW - 2, cellH - 2);

                                        if (kod >= 1 && kod <= 4)
                                        {
                                            var sedadlo = z.ObsazenaSedadla.FirstOrDefault(x => x.Radek == r && x.Sloupec == s);
                                            ISColor barvaVyplne = ISColor.LightGray;

                                            if (sedadlo != null)
                                            {
                                                switch (sedadlo.Stav)
                                                {
                                                    case StavSedadla.Muz: barvaVyplne = ISColor.CornflowerBlue; break;
                                                    case StavSedadla.Zena: barvaVyplne = ISColor.PaleVioletRed; break;
                                                    case StavSedadla.Ja: barvaVyplne = ISColor.Red; break;
                                                    case StavSedadla.ZenaKocarek: barvaVyplne = ISColor.Magenta; break;
                                                }
                                            }
                                            ctx.Fill(barvaVyplne, rect);
                                        }
                                        else if (kod == 9) ctx.Fill(ISColor.LightGreen, rect);
                                        else if (kod == 7)
                                        {
                                            var kloubRect = new RectangleF(rect.X, rect.Y + rect.Height / 4, rect.Width, rect.Height / 2);
                                            ctx.Fill(ISColor.DarkSlateGray, kloubRect);
                                        }
                                        else if (kod == 0 || kod == 5)
                                        {
                                            var zona = z.ObsazenaSedadla.FirstOrDefault(x => x.Radek == r && x.Sloupec == s);
                                            if (zona != null && (zona.StojiciPasazeri.Count > 0 || zona.PocetStojicichZde > 0))
                                                ctx.Fill(ISColor.LightYellow, rect);
                                        }
                                    }
                                }

                                idx = 0;
                                for (int r = 0; r < config.PocetRad; r++)
                                {
                                    for (int s = 0; s < config.PocetSloupcu; s++)
                                    {
                                        int kod = (idx < config.MapaData.Count) ? config.MapaData[idx] : 0;
                                        idx++;

                                        var rect = new RectangleF(s * cellW, r * cellH + headerHeight, cellW - 2, cellH - 2);

                                        if (kod >= 1 && kod <= 4)
                                        {
                                            var sedadlo = z.ObsazenaSedadla.FirstOrDefault(x => x.Radek == r && x.Sloupec == s);
                                            string nazevSedadla = ZiskejNazev(r, s, mapaNazvu);

                                            ISColor barvaRamce = ISColor.Black;
                                            ISColor barvaTextu = ISColor.Black;
                                            float sirkaRamce = 1;

                                            if (sedadlo != null)
                                            {
                                                if (sedadlo.Stav != StavSedadla.Prazdne) barvaTextu = ISColor.White;
                                                switch (sedadlo.Vek)
                                                {
                                                    case VekovaSkupina.Dite: barvaRamce = ISColor.LimeGreen; sirkaRamce = 4; break;
                                                    case VekovaSkupina.Senior: barvaRamce = ISColor.Orange; sirkaRamce = 4; break;
                                                    case VekovaSkupina.Adolescent: barvaRamce = ISColor.Purple; sirkaRamce = 4; break;
                                                    default: barvaRamce = ISColor.Black; sirkaRamce = 1; break;
                                                }
                                            }

                                            ctx.Draw(barvaRamce, sirkaRamce, rect);

                                            if (fontPopisky != null && !string.IsNullOrEmpty(nazevSedadla) && nazevSedadla != "?")
                                            {
                                                float textX = rect.X + 8;
                                                float textY = rect.Y + 10;
                                                ctx.DrawText(nazevSedadla, fontPopisky, barvaTextu, new ISPointF(textX, textY));
                                            }

                                            ISPointF[] triangle = null;
                                            switch (kod)
                                            {
                                                case 1: triangle = new[] { new ISPointF(rect.X + rect.Width / 2, rect.Y + 2), new ISPointF(rect.X + rect.Width / 2 - 3, rect.Y + 8), new ISPointF(rect.X + rect.Width / 2 + 3, rect.Y + 8) }; break;
                                                case 2: triangle = new[] { new ISPointF(rect.X + rect.Width / 2, rect.Y + rect.Height - 2), new ISPointF(rect.X + rect.Width / 2 - 3, rect.Y + rect.Height - 8), new ISPointF(rect.X + rect.Width / 2 + 3, rect.Y + rect.Height - 8) }; break;
                                                case 3: triangle = new[] { new ISPointF(rect.X + 2, rect.Y + rect.Height / 2), new ISPointF(rect.X + 8, rect.Y + rect.Height / 2 - 3), new ISPointF(rect.X + 8, rect.Y + rect.Height / 2 + 3) }; break;
                                                case 4: triangle = new[] { new ISPointF(rect.X + rect.Width - 2, rect.Y + rect.Height / 2), new ISPointF(rect.X + rect.Width - 8, rect.Y + rect.Height / 2 - 3), new ISPointF(rect.X + rect.Width - 8, rect.Y + rect.Height / 2 + 3) }; break;
                                            }
                                            if (triangle != null) ctx.FillPolygon(ISColor.Black, triangle);
                                        }
                                        else if (kod == 9)
                                        {
                                            if (mapaDveri.ContainsKey($"{r},{s}") && fontPopisky != null)
                                                ctx.DrawText(mapaDveri[$"{r},{s}"], fontPopisky, ISColor.Black, new ISPointF(rect.X + 12, rect.Y + 10));
                                        }
                                        else if (kod == 0 || kod == 5)
                                        {
                                            string nazevZony = ZiskejNazev(r, s, mapaZon);
                                            if (fontPopisky != null && !string.IsNullOrEmpty(nazevZony) && nazevZony != "?")
                                            {
                                                float textX = rect.X + 12;
                                                float textY = rect.Y + 10;
                                                ctx.DrawText(nazevZony, fontPopisky, ISColor.Gray, new ISPointF(textX, textY));
                                            }

                                            var zona = z.ObsazenaSedadla.FirstOrDefault(x => x.Radek == r && x.Sloupec == s);
                                            if (zona != null && (zona.StojiciPasazeri.Count > 0 || zona.PocetStojicichZde > 0))
                                            {
                                                var lide = zona.StojiciPasazeri;
                                                int pocetLidi = lide.Count > 0 ? lide.Count : zona.PocetStojicichZde;
                                                float dotD = 10f; float gap = 2f;
                                                float baseX = s * cellW; float baseY = r * cellH + headerHeight;

                                                for (int p = 0; p < pocetLidi; p++)
                                                {
                                                    ISColor bTecka = ISColor.Gray;
                                                    ISColor bObrys = ISColor.Black;
                                                    float sObrys = 0;
                                                    if (p < lide.Count)
                                                    {
                                                        switch (lide[p].Pohlavi)
                                                        {
                                                            case StavSedadla.Muz: bTecka = ISColor.CornflowerBlue; break;
                                                            case StavSedadla.Zena: bTecka = ISColor.PaleVioletRed; break;
                                                            case StavSedadla.ZenaKocarek: bTecka = ISColor.Magenta; break;
                                                            case StavSedadla.Ja: bTecka = ISColor.Red; break;
                                                        }
                                                        switch (lide[p].Vek)
                                                        {
                                                            case VekovaSkupina.Dite: bObrys = ISColor.LimeGreen; sObrys = 2; break;
                                                            case VekovaSkupina.Senior: bObrys = ISColor.Orange; sObrys = 2; break;
                                                            case VekovaSkupina.Adolescent: bObrys = ISColor.Purple; sObrys = 2; break;
                                                        }
                                                    }
                                                    int col = p % 3; int row = p / 3;
                                                    if (row > 2) break;
                                                    float dX = baseX + 4 + (col * (dotD + gap));
                                                    float dY = baseY + 4 + (row * (dotD + gap));
                                                    var circ = new EllipsePolygon(dX + dotD / 2, dY + dotD / 2, dotD / 2);
                                                    ctx.Fill(bTecka, circ);
                                                    if (sObrys > 0) ctx.Draw(bObrys, sObrys, circ);
                                                }
                                            }
                                        }
                                    }
                                }

                                if (fontCas != null)
                                {
                                    string casText = $"{z.Cas:HH:mm}";
                                    ctx.DrawText(casText, fontCas, ISColor.Black, new ISPointF(5, 20));
                                }
                                float progress = (float)(i + 1) / jizda.Zastavky.Count;
                                ctx.Fill(ISColor.Blue, new RectangleF(0, 0, width * progress, 10));
                            });

                            var meta = frame.Frames.RootFrame.Metadata.GetGifMetadata();
                            meta.FrameDelay = 100;
                            meta.DisposalMethod = GifDisposalMethod.RestoreToBackground;

                            gif.Frames.AddFrame(frame.Frames.RootFrame);
                            if (i == 0) gif.Frames.RemoveFrame(0);
                        }
                    }

                    string fileName = $"Jizda_{jizda.Linka}_{DateTime.Now:HHmm}.gif";
                    path = System.IO.Path.Combine(FileSystem.CacheDirectory, fileName);
                    await gif.SaveAsGifAsync(path);
                }
            });

            await Share.RequestAsync(new ShareFileRequest { Title = "GIF Animace", File = new ShareFile(path) });
        }
        catch (Exception ex)
        {
            await DisplayAlert("Chyba GIF", $"Nepodařilo se vytvořit GIF: {ex.Message}", "OK");
        }
        finally
        {
            btn.Text = originalText;
            btn.IsEnabled = true;
        }
    }

    // =================================================================================
    // GENERÁTOR HTML REPORTU
    // =================================================================================

    private async void OnGenerovatHtmlClicked(object sender, EventArgs e)
    {
        if (PickerJizdy.SelectedIndex == -1) { await DisplayAlert("Chyba", "Vyber jízdu.", "OK"); return; }

        var jizda = _nacteneJizdy[PickerJizdy.SelectedIndex];
        var tramvajConfig = await NacistConfigVozu(jizda.Vuz);
        if (tramvajConfig == null) { await DisplayAlert("Chyba", "Nenalezen konfigurační soubor vozu.", "OK"); return; }

        var mapaNazvu = VygenerovatMapuNazvu(tramvajConfig);
        var mapaZon = VygenerovatMapuZon(tramvajConfig);

        var prvniZaznam = jizda.Zastavky.FirstOrDefault();
        var posledniZaznam = jizda.Zastavky.LastOrDefault();

        string cisloLinky = "?";
        string smerLinky = "?";
        string casCesty = "0 minut";
        string usekText = "";

        try
        {
            if (jizda.Linka.Contains("(") && jizda.Linka.Contains("->"))
            {
                int indexZavorka = jizda.Linka.IndexOf('(');
                cisloLinky = jizda.Linka.Substring(0, indexZavorka).Trim();
                string obsahZavorky = jizda.Linka.Substring(indexZavorka + 1).Replace(")", "");
                var castiSmeru = obsahZavorky.Split(new[] { "->" }, StringSplitOptions.None);
                if (castiSmeru.Length > 1) smerLinky = castiSmeru[1].Trim();
                else smerLinky = obsahZavorky;
            }
            else
            {
                cisloLinky = jizda.Linka;
                smerLinky = "?";
            }
        }
        catch { cisloLinky = jizda.Linka; }

        if (prvniZaznam != null && posledniZaznam != null)
        {
            var diff = posledniZaznam.Cas - prvniZaznam.Cas;
            casCesty = $"{(int)diff.TotalMinutes} minut";
            usekText = $"{prvniZaznam.NazevZastavky} ({prvniZaznam.Cas:HH:mm}) → {posledniZaznam.NazevZastavky} ({posledniZaznam.Cas:HH:mm})";
        }

        var sb = new StringBuilder();

        sb.AppendLine("<!DOCTYPE html>");
        sb.AppendLine("<html><head><meta charset='utf-8'><meta name='viewport' content='width=device-width, initial-scale=1.0'>");
        sb.AppendLine("<style>");
        sb.AppendLine("body { font-family: 'Segoe UI', Roboto, Helvetica, Arial, sans-serif; padding: 20px; color: #333; background-color: #f4f4f9; }");
        sb.AppendLine(".container { max-width: 1200px; margin: 0 auto; background: white; padding: 30px; box-shadow: 0 4px 10px rgba(0,0,0,0.1); border-radius: 8px; }");
        sb.AppendLine(".layout-grid { display: flex; flex-wrap: wrap; gap: 30px; align-items: start; }");
        sb.AppendLine(".map-section { flex: 1; min-width: 300px; overflow-x: auto; }");
        sb.AppendLine(".log-section { flex: 2; min-width: 300px; }");
        sb.AppendLine("h1 { color: #2196F3; margin-top: 0; margin-bottom: 5px; font-size: 1.5em; }");
        sb.AppendLine(".header-info { margin-bottom: 20px; border-left: 4px solid #2196F3; background: #e3f2fd; padding: 10px 15px; border-radius: 0 5px 5px 0; }");
        sb.AppendLine(".header-info div { margin-bottom: 4px; }");
        sb.AppendLine("h2 { border-bottom: 2px solid #eee; padding-bottom: 10px; margin-top: 0; color: #555; }");
        sb.AppendLine(".tram-grid { display: grid; gap: 4px; padding: 10px; background: #fff; border: 1px solid #ddd; width: fit-content; margin: 0 auto; border-radius: 4px; }");
        sb.AppendLine(".cell { width: 40px; height: 40px; display: flex; align-items: center; justify-content: center; border: 1px solid #ddd; font-size: 11px; font-weight: bold; border-radius: 4px; position: relative; }");
        sb.AppendLine(".seat { background-color: #f5f5f5; color: #333; flex-direction: column; line-height: 1; }");
        sb.AppendLine(".seat .arrow { font-size: 10px; color: #888; margin-top: 2px; }");
        sb.AppendLine(".door { background-color: #e8f5e9; color: #2e7d32; border-color: #c8e6c9; }");
        sb.AppendLine(".standing { background-color: #fffde7; color: #9e9d24; border: 1px dashed #ccc; font-size: 10px; }");
        sb.AppendLine(".stairs { background-color: #ffebee; border: none; }");
        sb.AppendLine(".joint { background-color: #616161; border: none; }");
        sb.AppendLine(".aisle { border: none; background: transparent; }");
        sb.AppendLine("ul { list-style-type: none; padding: 0; }");
        sb.AppendLine("li { margin-bottom: 15px; padding: 10px 15px; border-left: 4px solid #2196F3; background: #fafafa; border-radius: 0 4px 4px 0; }");
        sb.AppendLine("li.interim { border-left-color: #bdbdbd; background: #fff; color: #666; font-style: italic; }");
        sb.AppendLine(".header-row { display: flex; justify-content: space-between; margin-bottom: 5px; }");
        sb.AppendLine(".time { font-weight: bold; color: #333; }");
        sb.AppendLine(".stop { color: #2196F3; font-weight: bold; font-size: 1.1em; }");
        sb.AppendLine(".interim-text { color: #757575; font-weight: normal; }");
        sb.AppendLine(".stojici { background: #ffebee; color: #c62828; padding: 2px 6px; border-radius: 4px; font-size: 0.9em; font-weight: bold; }");
        sb.AppendLine(".note { display: block; background: #fff9c4; padding: 8px; margin-top: 8px; font-style: italic; font-size: 0.9em; border-radius: 4px; border: 1px solid #fff59d; }");
        sb.AppendLine("</style></head><body>");
        sb.AppendLine("<div class='container'>");

        sb.AppendLine($"<h1>Linka č. {cisloLinky}, směr {smerLinky} (typ vozu: {jizda.Vuz})</h1>");
        sb.AppendLine("<div class='header-info'>");
        sb.AppendLine($"<div><strong>Úsek:</strong> {usekText}</div>");
        sb.AppendLine($"<div><strong>Čas cesty:</strong> {casCesty}</div>");
        sb.AppendLine("</div>");

        sb.AppendLine("<div class='layout-grid'>");

        sb.AppendLine("<div class='map-section'>");
        sb.AppendLine("<h2>Plánek vozu</h2>");
        sb.AppendLine($"<div class='tram-grid' style='grid-template-columns: repeat({tramvajConfig.PocetSloupcu}, auto);'>");

        int idx = 0;
        var listDveriProMapovaniHTML = new Dictionary<string, string>();
        char oznaceniDveriHTML = 'α';

        int tempIdx = 0;
        for (int r = 0; r < tramvajConfig.PocetRad; r++)
        {
            for (int s = 0; s < tramvajConfig.PocetSloupcu; s++)
            {
                if (tempIdx < tramvajConfig.MapaData.Count)
                {
                    int k = tramvajConfig.MapaData[tempIdx++];
                    if (k == 9)
                    {
                        string nazev = null;
                        if (listDveriProMapovaniHTML.ContainsKey($"{r},{s - 1}")) nazev = listDveriProMapovaniHTML[$"{r},{s - 1}"];
                        else if (listDveriProMapovaniHTML.ContainsKey($"{r - 1},{s}")) nazev = listDveriProMapovaniHTML[$"{r - 1},{s}"];
                        if (nazev == null) { nazev = oznaceniDveriHTML.ToString(); oznaceniDveriHTML++; }
                        listDveriProMapovaniHTML[$"{r},{s}"] = nazev;
                    }
                }
            }
        }

        for (int r = 0; r < tramvajConfig.PocetRad; r++)
        {
            for (int s = 0; s < tramvajConfig.PocetSloupcu; s++)
            {
                int kod = (idx < tramvajConfig.MapaData.Count) ? tramvajConfig.MapaData[idx] : 0;
                idx++;

                string cssClass = "aisle";
                string content = "&nbsp;";

                if (kod >= 1 && kod <= 4)
                {
                    cssClass = "cell seat";
                    string sipka = "";
                    switch (kod) { case 1: sipka = "▲"; break; case 2: sipka = "▼"; break; case 3: sipka = "◀"; break; case 4: sipka = "▶"; break; }
                    content = $"{ZiskejNazev(r, s, mapaNazvu)}<span class='arrow'>{sipka}</span>";
                }
                else if (kod == 9)
                {
                    cssClass = "cell door";
                    content = listDveriProMapovaniHTML.ContainsKey($"{r},{s}") ? listDveriProMapovaniHTML[$"{r},{s}"] : "";
                }
                else if (kod == 0 || kod == 5)
                {
                    string nazevZony = ZiskejNazev(r, s, mapaZon);
                    if (nazevZony != "?")
                    {
                        cssClass = "cell standing";
                        content = nazevZony;
                    }
                }
                else if (kod == 8) { cssClass = "cell stairs"; content = ""; }
                else if (kod == 7) { cssClass = "cell joint"; content = ""; }

                sb.AppendLine($"<div class='{cssClass}'>{content}</div>");
            }
        }
        sb.AppendLine("</div></div>");

        // --- VLOŽENÍ STATISTIKY A ANALÝZY ---
        string statistikaHtml = GenerovatTabulkuStatistik(jizda, tramvajConfig, mapaNazvu);
        string analyzaHtml = GenerovatAnalyzuChovani(jizda, tramvajConfig, mapaNazvu);

        sb.AppendLine("<div class='stats-section' style='margin-top: 30px;'>");
        sb.AppendLine(statistikaHtml);
        sb.AppendLine(analyzaHtml);
        sb.AppendLine("</div>");
        // ------------------------------------

        sb.AppendLine("<div class='log-section'>");
        sb.AppendLine("<h2>Průběh jízdy</h2>");
        sb.AppendLine("<ul>");

        List<Sedadlo> predchoziStav = new List<Sedadlo>();
        bool isFirstStop = true;

        foreach (var zastavka in jizda.Zastavky)
        {
            bool isInterim = zastavka.NazevZastavky.Contains("➝") || zastavka.NazevZastavky.Contains("Jízda");
            string liClass = isInterim ? "class='interim'" : "";

            sb.AppendLine($"<li {liClass}>");
            sb.AppendLine("<div class='header-row'>");

            string nazevZastavkyHTML = zastavka.NazevZastavky;
            string classStop = "stop";

            if (isFirstStop)
            {
                nazevZastavkyHTML += " <span style='font-size:0.8em; color:#4CAF50;'>(Nástup)</span>";
                isFirstStop = false;
            }
            else if (isInterim)
            {
                classStop = "interim-text";
            }

            sb.AppendLine($"<div><span class='time'>{zastavka.Cas:HH:mm}</span> &nbsp; <span class='{classStop}'>{nazevZastavkyHTML}</span></div>");

            if (zastavka.PocetStojicich > 0)
                sb.AppendLine($"<div class='stojici'>Stojících celkem: {zastavka.PocetStojicich}</div>");

            sb.AppendLine("</div>");

            var zmeny = NajitZmenySeparovane(predchoziStav, zastavka.ObsazenaSedadla, mapaNazvu, mapaZon);

            if (zmeny.Count > 0)
            {
                foreach (var zmena in zmeny) sb.AppendLine($"<div>• {zmena}</div>");
            }
            else
            {
                if (!isInterim) sb.AppendLine("<div style='color:#999'>• (Beze změny)</div>");
                else sb.AppendLine("<div style='color:#999; font-size:0.9em'>• (Beze změny)</div>");
            }

            if (!string.IsNullOrWhiteSpace(zastavka.Poznamka))
            {
                sb.AppendLine($"<span class='note'>Poznámka: {zastavka.Poznamka}</span>");
            }
            sb.AppendLine("</li>");
            predchoziStav = zastavka.ObsazenaSedadla;
        }
        sb.AppendLine("</ul>");
        sb.AppendLine("</div>");
        sb.AppendLine("</div>");
        sb.AppendLine("</div></body></html>");

        string sanitizedSmer = string.Join("_", smerLinky.Split(System.IO.Path.GetInvalidFileNameChars()));
        string casFileName = jizda.Datum.ToString("d.M. H-mm");

        string fileName = $"Report {_cisloReportuRelace} - Linka {cisloLinky} směr {sanitizedSmer} {casFileName}.html";
        _cisloReportuRelace++;

        string filePath = System.IO.Path.Combine(FileSystem.CacheDirectory, fileName);
        await File.WriteAllTextAsync(filePath, sb.ToString());

        await Share.RequestAsync(new ShareFileRequest
        {
            Title = System.IO.Path.GetFileNameWithoutExtension(fileName),
            File = new ShareFile(filePath)
        });
    }

    // =================================================================================
    // POMOCNÉ TŘÍDY A METODY
    // =================================================================================

    private class PoziceOsoby
    {
        public int Id { get; set; }
        public string Misto { get; set; }
        public string PopisOsoby { get; set; }
        public StavSedadla Rod { get; set; }
        public string Dvere { get; set; }
    }

    private class ZmenaLog
    {
        public int Id { get; set; }
        public string Text { get; set; }
    }

    private List<string> NajitZmenySeparovane(List<Sedadlo> stary, List<Sedadlo> novy, Dictionary<string, string> nazvySedadla, Dictionary<string, string> nazvyZon)
    {
        var zmenyObjekty = new List<ZmenaLog>();

        var lideStary = ZiskejSeznamLidi(stary, nazvySedadla, nazvyZon);
        var lideNovy = ZiskejSeznamLidi(novy, nazvySedadla, nazvyZon);

        foreach (var pNovy in lideNovy)
        {
            var pStary = lideStary.FirstOrDefault(x => x.Id == pNovy.Id);

            bool isZena = pNovy.Rod == StavSedadla.Zena || pNovy.Rod == StavSedadla.ZenaKocarek;
            string suffix = isZena ? "a" : "";

            if (pStary != null)
            {
                if (pStary.Misto != pNovy.Misto)
                {
                    zmenyObjekty.Add(new ZmenaLog
                    {
                        Id = pNovy.Id,
                        Text = $"{pNovy.PopisOsoby} se přesunul{suffix} z: {pStary.Misto} na: {pNovy.Misto}"
                    });
                }
            }
            else
            {
                string infoDvere = (pNovy.Dvere != "?" && !string.IsNullOrEmpty(pNovy.Dvere)) ? $" (dveřmi {pNovy.Dvere})" : "";

                zmenyObjekty.Add(new ZmenaLog
                {
                    Id = pNovy.Id,
                    Text = $"{pNovy.PopisOsoby} nastoupil{suffix} na: {pNovy.Misto}{infoDvere}"
                });
            }
        }

        foreach (var pStary in lideStary)
        {
            if (!lideNovy.Any(x => x.Id == pStary.Id))
            {
                bool isZena = pStary.Rod == StavSedadla.Zena || pStary.Rod == StavSedadla.ZenaKocarek;
                string suffix = isZena ? "a" : "";

                zmenyObjekty.Add(new ZmenaLog
                {
                    Id = pStary.Id,
                    Text = $"{pStary.PopisOsoby} vystoupil{suffix} z: {pStary.Misto}"
                });
            }
        }

        return zmenyObjekty.OrderBy(z => z.Id).Select(z => z.Text).ToList();
    }

    private List<PoziceOsoby> ZiskejSeznamLidi(List<Sedadlo> sedadla, Dictionary<string, string> nSed, Dictionary<string, string> nZon)
    {
        var list = new List<PoziceOsoby>();

        foreach (var s in sedadla)
        {
            if (s.IdOsoby.HasValue && s.Orientace != 0)
            {
                string nazev = ZiskejNazev(s.Radek, s.Sloupec, nSed);
                string orientace = PrelozOrientaci(s.Orientace);

                string idPart = s.IdOsoby.HasValue ? $" [{s.IdOsoby}]" : "";
                string popis = $"{PrelozStav(s.Stav)}{idPart} ({PrelozVek(s.Vek)})";

                list.Add(new PoziceOsoby
                {
                    Id = s.IdOsoby.Value,
                    Misto = $"Sedadlo {nazev} {orientace}",
                    PopisOsoby = popis,
                    Rod = s.Stav,
                    Dvere = s.VstupniDvere
                });
            }

            if (s.StojiciPasazeri != null)
            {
                string nazevZony = ZiskejNazev(s.Radek, s.Sloupec, nZon);
                if (nazevZony == "?") nazevZony = s.Nazev;

                foreach (var p in s.StojiciPasazeri)
                {
                    if (p.IdOsoby.HasValue)
                    {
                        string idPart = p.IdOsoby.HasValue ? $" [{p.IdOsoby}]" : "";
                        string popis = $"{PrelozStav(p.Pohlavi)}{idPart} ({PrelozVek(p.Vek)})";

                        list.Add(new PoziceOsoby
                        {
                            Id = p.IdOsoby.Value,
                            Misto = $"Zóna {nazevZony}",
                            PopisOsoby = popis,
                            Rod = p.Pohlavi,
                            Dvere = s.VstupniDvere
                        });
                    }
                }
            }
        }
        return list;
    }

    private string PrelozOrientaci(int o) => o switch { 1 => "(po směru)", 2 => "(proti směru)", 3 => "(bokem)", 4 => "(bokem)", _ => "" };

    private string PrelozStav(StavSedadla stav) => stav switch
    {
        StavSedadla.Muz => "Muž",
        StavSedadla.Zena => "Žena",
        StavSedadla.ZenaKocarek => "Žena s kočárkem",
        StavSedadla.Ja => "JÁ (Datař)",
        _ => "Někdo"
    };

    private string PrelozVek(VekovaSkupina vek) => vek switch
    {
        VekovaSkupina.Dospely => "Dospělý",
        VekovaSkupina.Dite => "Dítě",
        VekovaSkupina.Senior => "Senior",
        VekovaSkupina.Adolescent => "Adolescent",
        _ => vek.ToString()
    };

    private string ZiskejNazev(int r, int s, Dictionary<string, string> mapa) => mapa.ContainsKey($"{r},{s}") ? mapa[$"{r},{s}"] : "?";

    private Dictionary<string, string> VygenerovatMapuNazvu(TramvajConfig config)
    {
        var mapa = new Dictionary<string, string>();
        int pocitadlo = 0, idx = 0;
        for (int r = 0; r < config.PocetRad; r++)
            for (int s = 0; s < config.PocetSloupcu; s++)
            {
                if (idx >= config.MapaData.Count) break;
                int kod = config.MapaData[idx++];
                if (kod >= 1 && kod <= 4) mapa.Add($"{r},{s}", GenerujNazevSedadla(pocitadlo++));
            }
        return mapa;
    }

    private Dictionary<string, string> VygenerovatMapuZon(TramvajConfig config)
    {
        var mapa = new Dictionary<string, string>();
        int idx = 0;
        char pismeno = 'A';
        for (int r = 0; r < config.PocetRad; r++)
            for (int s = 0; s < config.PocetSloupcu; s++)
            {
                if (idx >= config.MapaData.Count) break;
                int kod = config.MapaData[idx++];
                if (kod == 0 || kod == 5)
                {
                    string nazev = pismeno.ToString();
                    pismeno++;
                    if (pismeno > 'Z') pismeno = 'A';
                    mapa.Add($"{r},{s}", nazev);
                }
            }
        return mapa;
    }

    private string GenerujNazevSedadla(int index)
    {
        string nazev = "";
        while (true) { nazev = (char)('A' + (index % 26)) + nazev; index = (index / 26) - 1; if (index < 0) break; }
        return nazev;
    }

    private async Task<TramvajConfig?> NacistConfigVozu(string vuz)
    {
        string soubor = $"tram_{vuz.Replace(" ", "_")}.json";
        string cesta = System.IO.Path.Combine(FileSystem.AppDataDirectory, soubor);
        if (!File.Exists(cesta)) return null;
        try { return JsonSerializer.Deserialize<TramvajConfig>(await File.ReadAllTextAsync(cesta)); } catch { return null; }
    }

    private async void OnImportModely(object sender, EventArgs e)
    {
        try
        {
            var result = await FilePicker.Default.PickAsync(new PickOptions { PickerTitle = "Vyber soubor s modely (.json)" });
            if (result != null)
            {
                if (!await DisplayAlert("Import", $"Načíst modely ze souboru {result.FileName}?", "Ano", "Ne")) return;
                using var stream = await result.OpenReadAsync();
                using var reader = new StreamReader(stream);
                string json = await reader.ReadToEndAsync();
                var modely = JsonSerializer.Deserialize<List<string>>(json);
                if (modely != null)
                {
                    foreach (var m in modely)
                    {
                        var c = JsonSerializer.Deserialize<TramvajConfig>(m);
                        if (c != null)
                        {
                            string fileName = $"tram_{c.Nazev.Replace(" ", "_")}.json";
                            await File.WriteAllTextAsync(System.IO.Path.Combine(FileSystem.AppDataDirectory, fileName), m);
                        }
                    }
                    await DisplayAlert("Hotovo", "Modely importovány.", "OK");
                }
            }
        }
        catch (Exception ex) { await DisplayAlert("Chyba", $"Chyba: {ex.Message}", "OK"); }
    }

    private async void OnImportHistorie(object sender, EventArgs e)
    {
        try
        {
            var result = await FilePicker.Default.PickAsync(new PickOptions { PickerTitle = "Vyber soubor historie (.json)" });
            if (result != null)
            {
                if (!await DisplayAlert("Import", $"Načíst historii?", "Ano", "Ne")) return;
                using var stream = await result.OpenReadAsync();
                using var reader = new StreamReader(stream);
                string json = await reader.ReadToEndAsync();
                await File.WriteAllTextAsync(System.IO.Path.Combine(FileSystem.AppDataDirectory, "historie_jizd.json"), json);
                await DisplayAlert("Hotovo", "Historie importována.", "OK");
                NacistSeznamJizd();
            }
        }
        catch (Exception ex) { await DisplayAlert("Chyba", $"Chyba: {ex.Message}", "OK"); }
    }

    private async void OnExportModely(object sender, EventArgs e)
    {
        var data = new List<string>();
        var soubory = Directory.GetFiles(FileSystem.AppDataDirectory, "tram_*.json");
        foreach (var s in soubory) data.Add(await File.ReadAllTextAsync(s));
        string json = JsonSerializer.Serialize(data);
        string fileName = $"Export_Modely_{DateTime.Now:yyyyMMdd_HHmm}.json";
        string exportPath = System.IO.Path.Combine(FileSystem.CacheDirectory, fileName);
        await File.WriteAllTextAsync(exportPath, json);
        await Share.RequestAsync(new ShareFileRequest { Title = "Export Modelů", File = new ShareFile(exportPath) });
    }

    private async void OnExportHistorie(object sender, EventArgs e)
    {
        string path = System.IO.Path.Combine(FileSystem.AppDataDirectory, "historie_jizd.json");
        if (File.Exists(path))
        {
            string json = await File.ReadAllTextAsync(path);
            string fileName = $"Export_Historie_{DateTime.Now:yyyyMMdd_HHmm}.json";
            string exportPath = System.IO.Path.Combine(FileSystem.CacheDirectory, fileName);
            await File.WriteAllTextAsync(exportPath, json);
            await Share.RequestAsync(new ShareFileRequest { Title = "Export Historie", File = new ShareFile(exportPath) });
        }
    }

    // =================================================================================
    // NOVÁ METODA 1: VÝPOČET STATISTIKY (TABULKY) s detekcí Vis-à-Vis, Okna a Uličky
    // =================================================================================
    private string GenerovatTabulkuStatistik(Jizda jizda, TramvajConfig config, Dictionary<string, string> mapaNazvu)
    {
        HashSet<int> unikatniLideTotal = new HashSet<int>();
        HashSet<int> unikatniStojici = new HashSet<int>();

        HashSet<int> lideCtyrsedacka = new HashSet<int>();        // 2+2 proti sobě
        HashSet<int> lideJednoProtiSobe = new HashSet<int>();     // 1+1 proti sobě
        HashSet<int> lideDvojsedackaOkno = new HashSet<int>();    // Klasická dvojka - okno
        HashSet<int> lideDvojsedackaUlicka = new HashSet<int>();  // Klasická dvojka - ulička
        HashSet<int> lideJednosedacka = new HashSet<int>();       // Klasická jednička
        HashSet<int> lideNaBoku = new HashSet<int>();             // Metro styl

        HashSet<string> unikatniDvojice = new HashSet<string>();
        List<string> poznamkyPresedani = new List<string>();
        int pocetPresednuti = 0;

        Dictionary<int, string> posledniPoziceOsoby = new Dictionary<int, string>();
        Dictionary<int, bool> osobaSedela = new Dictionary<int, bool>();

        // ANALÝZA ROZLOŽENÍ VOZU
        Dictionary<string, int> typySedadel = new Dictionary<string, int>();

        bool JeSedadlo(int r, int s)
        {
            if (r < 0 || r >= config.PocetRad || s < 0 || s >= config.PocetSloupcu) return false;
            int i = (r * config.PocetSloupcu) + s;
            if (i >= config.MapaData.Count) return false;
            int k = config.MapaData[i];
            return k >= 1 && k <= 4;
        }

        int GetOrientace(int r, int s)
        {
            if (r < 0 || r >= config.PocetRad || s < 0 || s >= config.PocetSloupcu) return 0;
            int i = (r * config.PocetSloupcu) + s;
            return (i < config.MapaData.Count) ? config.MapaData[i] : 0;
        }

        int idx = 0;
        for (int r = 0; r < config.PocetRad; r++)
        {
            for (int s = 0; s < config.PocetSloupcu; s++)
            {
                int kod = (idx < config.MapaData.Count) ? config.MapaData[idx] : 0;
                idx++;

                if (kod >= 1 && kod <= 4)
                {
                    if (kod == 3 || kod == 4) { typySedadel[$"{r},{s}"] = 6; continue; }

                    bool maSousedaVlevo = JeSedadlo(r, s - 1);
                    bool maSousedaVpravo = JeSedadlo(r, s + 1);
                    bool maSousedaHorizontalne = maSousedaVlevo || maSousedaVpravo;

                    bool jeVisAVis = false;
                    if (kod == 2 && GetOrientace(r + 1, s) == 1) jeVisAVis = true;
                    if (kod == 1 && GetOrientace(r - 1, s) == 2) jeVisAVis = true;

                    if (jeVisAVis)
                    {
                        if (maSousedaHorizontalne) typySedadel[$"{r},{s}"] = 1; // Čtyřsedačka
                        else typySedadel[$"{r},{s}"] = 2; // Jedno proti sobě
                    }
                    else
                    {
                        if (!maSousedaHorizontalne) typySedadel[$"{r},{s}"] = 5; // Jednosedačka
                        else
                        {
                            bool jeKrajVozu = (s == 0 || s == config.PocetSloupcu - 1);
                            if (jeKrajVozu) typySedadel[$"{r},{s}"] = 3; // Okno
                            else typySedadel[$"{r},{s}"] = 4; // Ulička
                        }
                    }
                }
            }
        }

        // Pomocná funkce pro popis místa
        string ZiskejPopisMista(int r, int s, int orientace)
        {
            string klic = $"{r},{s}";
            if (!typySedadel.ContainsKey(klic)) return "neznámé místo";

            int typ = typySedadel[klic];
            string typStr = typ switch
            {
                1 => "čtyřsedačka",
                2 => "jednosedačka",
                3 => "dvojsedačka",
                4 => "dvojsedačka",
                5 => "jednosedačka",
                6 => "bokem",
                _ => "sedadlo"
            };

            string smerStr = orientace switch
            {
                1 => "ve směru",
                2 => "v protisměru",
                3 => "bokem",
                4 => "bokem",
                _ => ""
            };

            string poziceStr = "";
            if (typ == 1 || typ == 3 || typ == 4) // U dvojsedaček a čtyřsedaček řešíme okno/uličku
            {
                bool jeKrajVozu = (s == 0 || s == config.PocetSloupcu - 1);
                poziceStr = jeKrajVozu ? "okno" : "ulička";
            }

            return $"{typStr} {smerStr} {poziceStr}".Trim();
        }

        // PRŮCHOD JÍZDOU
        foreach (var zastavka in jizda.Zastavky)
        {
            foreach (var sedadlo in zastavka.ObsazenaSedadla)
            {
                if (sedadlo.IdOsoby.HasValue && sedadlo.Orientace != 0)
                {
                    int id = sedadlo.IdOsoby.Value;
                    string klic = $"{sedadlo.Radek},{sedadlo.Sloupec}";

                    unikatniLideTotal.Add(id);

                    if (typySedadel.ContainsKey(klic))
                    {
                        int typ = typySedadel[klic];
                        switch (typ)
                        {
                            case 1: lideCtyrsedacka.Add(id); break;
                            case 2: lideJednoProtiSobe.Add(id); break;
                            case 3: lideDvojsedackaOkno.Add(id); break;
                            case 4: lideDvojsedackaUlicka.Add(id); break;
                            case 5: lideJednosedacka.Add(id); break;
                            case 6: lideNaBoku.Add(id); break;
                        }
                    }

                    var soused = zastavka.ObsazenaSedadla.FirstOrDefault(x => x.Radek == sedadlo.Radek && x.Sloupec == sedadlo.Sloupec + 1 && x.Orientace != 0 && x.IdOsoby.HasValue);
                    if (soused != null)
                    {
                        int id1 = id;
                        int id2 = soused.IdOsoby.Value;
                        unikatniDvojice.Add($"{Math.Min(id1, id2)}-{Math.Max(id1, id2)}");
                    }

                    if (posledniPoziceOsoby.ContainsKey(id))
                    {
                        string minulaPoziceString = posledniPoziceOsoby[id];
                        string aktualniPoziceString = $"{sedadlo.Radek},{sedadlo.Sloupec}";
                        bool minuleSedel = osobaSedela[id];

                        if (minulaPoziceString != aktualniPoziceString && minuleSedel)
                        {
                            var oldCoords = minulaPoziceString.Split(',');
                            int oldR = int.Parse(oldCoords[0]);
                            int oldS = int.Parse(oldCoords[1]);
                            int oldOrientace = GetOrientace(oldR, oldS);

                            string nazevStary = mapaNazvu.ContainsKey(minulaPoziceString) ? mapaNazvu[minulaPoziceString] : "?";
                            string popisStary = ZiskejPopisMista(oldR, oldS, oldOrientace);

                            string nazevNovy = mapaNazvu.ContainsKey(aktualniPoziceString) ? mapaNazvu[aktualniPoziceString] : "?";
                            string popisNovy = ZiskejPopisMista(sedadlo.Radek, sedadlo.Sloupec, sedadlo.Orientace);

                            string rod = sedadlo.Stav == StavSedadla.Zena || sedadlo.Stav == StavSedadla.ZenaKocarek ? "Žena" : "Muž";

                            string infoNaproti = "";
                            if (typySedadel.ContainsKey(aktualniPoziceString) && (typySedadel[aktualniPoziceString] == 1 || typySedadel[aktualniPoziceString] == 2))
                            {
                                int rNaproti = -1;
                                if (sedadlo.Orientace == 1) rNaproti = sedadlo.Radek - 1;
                                else if (sedadlo.Orientace == 2) rNaproti = sedadlo.Radek + 1;

                                var osobaNaproti = zastavka.ObsazenaSedadla.FirstOrDefault(x => x.Radek == rNaproti && x.Sloupec == sedadlo.Sloupec && x.IdOsoby.HasValue && x.IdOsoby != id);
                                if (osobaNaproti != null)
                                {
                                    string rodNaproti = osobaNaproti.Stav == StavSedadla.Zena || osobaNaproti.Stav == StavSedadla.ZenaKocarek ? "žena" : "muž";
                                    string slovesoNaproti = osobaNaproti.Stav == StavSedadla.Zena || osobaNaproti.Stav == StavSedadla.ZenaKocarek ? "seděla" : "seděl";
                                    string nazevNaproti = mapaNazvu.ContainsKey($"{rNaproti},{sedadlo.Sloupec}") ? mapaNazvu[$"{rNaproti},{sedadlo.Sloupec}"] : "?";
                                    string popisNaproti = ZiskejPopisMista(rNaproti, sedadlo.Sloupec, osobaNaproti.Orientace);

                                    infoNaproti = $" naproti němu {slovesoNaproti} {rodNaproti} [{osobaNaproti.IdOsoby}] na místě {nazevNaproti} ({popisNaproti})";
                                }
                            }

                            pocetPresednuti++;
                            poznamkyPresedani.Add($"{zastavka.Cas:HH:mm} {rod} [{id}] si přesedl z místa {nazevStary} ({popisStary}) na místo {nazevNovy} ({popisNovy}){infoNaproti}");

                            posledniPoziceOsoby[id] = aktualniPoziceString;
                        }
                        else if (!minuleSedel)
                        {
                            posledniPoziceOsoby[id] = aktualniPoziceString;
                            osobaSedela[id] = true;
                        }
                    }
                    else
                    {
                        posledniPoziceOsoby[id] = klic;
                        osobaSedela[id] = true;
                    }
                }

                if (sedadlo.StojiciPasazeri != null)
                {
                    foreach (var p in sedadlo.StojiciPasazeri)
                    {
                        if (p.IdOsoby.HasValue)
                        {
                            int id = p.IdOsoby.Value;
                            unikatniLideTotal.Add(id);
                            unikatniStojici.Add(id);
                            string klic = $"{sedadlo.Radek},{sedadlo.Sloupec}";
                            posledniPoziceOsoby[id] = klic;
                            osobaSedela[id] = false;
                        }
                    }
                }
            }
        }

        var sb = new StringBuilder();
        sb.AppendLine("<h2>Statistika a obsazenost</h2>");
        sb.AppendLine("<table style='width:100%; border-collapse: collapse; margin-bottom: 20px; font-family: sans-serif; font-size: 0.9em;'>");

        string styleTh = "border: 1px solid #ddd; padding: 8px; background-color: #f2f2f2; text-align: left;";
        string styleTd = "border: 1px solid #ddd; padding: 8px;";

        sb.AppendLine($"<tr><th style='{styleTh}'>Kategorie</th><th style='{styleTh}'>Počet / záznam</th></tr>");
        sb.AppendLine($"<tr><td style='{styleTd}'><b>Celkový počet lidí v dohledu</b></td><td style='{styleTd}'>{unikatniLideTotal.Count}</td></tr>");
        sb.AppendLine($"<tr><td style='{styleTd}'><b>Čtyřsedačka (Vis-à-Vis)</b></td><td style='{styleTd}'>{lideCtyrsedacka.Count}</td></tr>");
        if (lideJednoProtiSobe.Count > 0) sb.AppendLine($"<tr><td style='{styleTd}'><b>Jednosedačka (proti sobě)</b></td><td style='{styleTd}'>{lideJednoProtiSobe.Count}</td></tr>");
        sb.AppendLine($"<tr><td style='{styleTd}'><b>Dvojsedačka – u okna</b></td><td style='{styleTd}'>{lideDvojsedackaOkno.Count}</td></tr>");
        sb.AppendLine($"<tr><td style='{styleTd}'><b>Dvojsedačka – do uličky</b></td><td style='{styleTd}'>{lideDvojsedackaUlicka.Count}</td></tr>");
        sb.AppendLine($"<tr><td style='{styleTd}'><b>Jednosedačka (klasická)</b></td><td style='{styleTd}'>{lideJednosedacka.Count}</td></tr>");
        if (lideNaBoku.Count > 0) sb.AppendLine($"<tr><td style='{styleTd}'><b>Pás sedaček na boku</b></td><td style='{styleTd}'>{lideNaBoku.Count}</td></tr>");
        sb.AppendLine($"<tr><td style='{styleTd}'><b>Stojící cestující</b></td><td style='{styleTd}'>{unikatniStojici.Count}</td></tr>");
        sb.AppendLine($"<tr><td style='{styleTd}'><b>Dvojice (v rámci dvojsedaček)</b></td><td style='{styleTd}'>{unikatniDvojice.Count} párů ({unikatniDvojice.Count * 2} osoby)</td></tr>");
        sb.AppendLine($"<tr><td style='{styleTd}'><b>Přisedají si (přesednutí)</b></td><td style='{styleTd}'>{pocetPresednuti}</td></tr>");
        sb.AppendLine("</table>");

        if (poznamkyPresedani.Count > 0)
        {
            sb.AppendLine("<div style='background-color: #fff9c4; padding: 10px; border-radius: 5px; font-size: 0.85em; margin-bottom: 20px;'>");
            sb.AppendLine("<strong>Poznámky k přesedajícím:</strong><ul style='margin-top:5px; margin-bottom:0;'>");
            foreach (var pozn in poznamkyPresedani) sb.AppendLine($"<li>{pozn}</li>");
            sb.AppendLine("</ul></div>");
        }

        return sb.ToString();
    }

    // =================================================================================
    // NOVÁ METODA 2: AUTOMATICKÁ ANALÝZA CHOVÁNÍ (S vylepšeným popisem)
    // =================================================================================
    private string GenerovatAnalyzuChovani(Jizda jizda, TramvajConfig config, Dictionary<string, string> mapaNazvu)
    {
        var sb = new StringBuilder();
        sb.AppendLine("<h3>Automatická detekce jevů (BETA)</h3>");
        sb.AppendLine("<ul>");

        int pocetSedadleCelkem = config.MapaData.Count(x => x >= 1 && x <= 4);

        // --- Definice typů sedadel (identická logika jako ve statistice) ---
        Dictionary<string, int> typySedadel = new Dictionary<string, int>();
        bool JeSedadlo(int r, int s)
        {
            if (r < 0 || r >= config.PocetRad || s < 0 || s >= config.PocetSloupcu) return false;
            int i = (r * config.PocetSloupcu) + s;
            if (i >= config.MapaData.Count) return false;
            int k = config.MapaData[i];
            return k >= 1 && k <= 4;
        }
        int GetOrientace(int r, int s)
        {
            if (r < 0 || r >= config.PocetRad || s < 0 || s >= config.PocetSloupcu) return 0;
            int i = (r * config.PocetSloupcu) + s;
            return (i < config.MapaData.Count) ? config.MapaData[i] : 0;
        }
        int idx = 0;
        for (int r = 0; r < config.PocetRad; r++)
        {
            for (int s = 0; s < config.PocetSloupcu; s++)
            {
                int kod = (idx < config.MapaData.Count) ? config.MapaData[idx] : 0;
                idx++;
                if (kod >= 1 && kod <= 4)
                {
                    if (kod == 3 || kod == 4) { typySedadel[$"{r},{s}"] = 6; continue; }
                    bool maSousedaHorizontalne = JeSedadlo(r, s - 1) || JeSedadlo(r, s + 1);
                    bool jeVisAVis = (kod == 2 && GetOrientace(r + 1, s) == 1) || (kod == 1 && GetOrientace(r - 1, s) == 2);
                    if (jeVisAVis) typySedadel[$"{r},{s}"] = maSousedaHorizontalne ? 1 : 2;
                    else typySedadel[$"{r},{s}"] = !maSousedaHorizontalne ? 5 : ((s == 0 || s == config.PocetSloupcu - 1) ? 3 : 4);
                }
            }
        }

        string ZiskejPopisMista(int r, int s, int orientace)
        {
            string klic = $"{r},{s}";
            if (!typySedadel.ContainsKey(klic)) return "neznámé místo";
            int typ = typySedadel[klic];
            string typStr = typ switch { 1 => "čtyřsedačka", 2 => "jednosedačka", 3 => "dvojsedačka", 4 => "dvojsedačka", 5 => "jednosedačka", 6 => "bokem", _ => "sedadlo" };
            string smerStr = orientace switch { 1 => "ve směru", 2 => "v protisměru", 3 => "bokem", 4 => "bokem", _ => "" };
            string poziceStr = (typ == 1 || typ == 3 || typ == 4) ? ((s == 0 || s == config.PocetSloupcu - 1) ? "okno" : "ulička") : "";
            return $"{typStr} {smerStr} {poziceStr}".Trim();
        }

        for (int i = 0; i < jizda.Zastavky.Count; i++)
        {
            var aktualniZastavka = jizda.Zastavky[i];
            var minulaZastavka = (i > 0) ? jizda.Zastavky[i - 1] : null;

            var lideTed = aktualniZastavka.ObsazenaSedadla.Where(s => s.IdOsoby.HasValue).ToList();
            var lideMinule = minulaZastavka != null ? minulaZastavka.ObsazenaSedadla.Where(s => s.IdOsoby.HasValue).Select(s => s.IdOsoby.Value).ToList() : new List<int>();
            var nastupujici = lideTed.Where(s => !lideMinule.Contains(s.IdOsoby.Value)).ToList();
            int pocetVolnychDvojsedacek = SpocitatVolneDvojsedacky(aktualniZastavka.ObsazenaSedadla, config);
            int pocetObsazenychSedadle = lideTed.Count(x => x.Orientace != 0);
            int pocetVolnychSedadle = pocetSedadleCelkem - pocetObsazenychSedadle;

            // A) DETEKCE SKUPIN
            if (nastupujici.Count > 1)
            {
                var skupiny = HledatSkupinyPodleSezeni(nastupujici);
                foreach (var skupina in skupiny)
                {
                    var clenove = new List<Sedadlo>();
                    foreach (int id in skupina) clenove.Add(nastupujici.First(x => x.IdOsoby == id));

                    var popisyClenu = new List<string>();
                    foreach (var clen in clenove)
                    {
                        string rod = clen.Stav == StavSedadla.Zena || clen.Stav == StavSedadla.ZenaKocarek ? "Žena" : "Muž";
                        string vekStr = PrelozVek(clen.Vek);
                        string nazevSedadla = mapaNazvu.ContainsKey($"{clen.Radek},{clen.Sloupec}") ? mapaNazvu[$"{clen.Radek},{clen.Sloupec}"] : "?";
                        string popis = ZiskejPopisMista(clen.Radek, clen.Sloupec, clen.Orientace);
                        popisyClenu.Add($"{rod} [{clen.IdOsoby}] ({vekStr}) (sedadlo {nazevSedadla} - {popis})");
                    }

                    string odhadVztahu = OdhadnoutVztah(clenove);

                    sb.AppendLine($"<li>⏱ <b>{aktualniZastavka.Cas:HH:mm} ({aktualniZastavka.NazevZastavky})</b>: " +
                                  $"{string.Join(" a ", popisyClenu)} nastoupili spolu a sedli si k sobě. " +
                                  $"<span style='color:green'>({odhadVztahu})</span></li>");
                }
            }

            // B) DETEKCE VETŘELCŮ
            foreach (var novacek in nastupujici)
            {
                if (novacek.Orientace != 0)
                {
                    if (MaSouseda(novacek, aktualniZastavka.ObsazenaSedadla) && pocetVolnychDvojsedacek > 2)
                    {
                        var sousedId = ZiskejIdSouseda(novacek, aktualniZastavka.ObsazenaSedadla);
                        if (sousedId.HasValue && lideMinule.Contains(sousedId.Value))
                        {
                            string rod = novacek.Stav == StavSedadla.Zena || novacek.Stav == StavSedadla.ZenaKocarek ? "Žena" : "Muž";
                            string vekStr = PrelozVek(novacek.Vek);
                            string nazev = mapaNazvu.ContainsKey($"{novacek.Radek},{novacek.Sloupec}") ? mapaNazvu[$"{novacek.Radek},{novacek.Sloupec}"] : "?";
                            string popis = ZiskejPopisMista(novacek.Radek, novacek.Sloupec, novacek.Orientace);

                            sb.AppendLine($"<li>⚠️ <b>{aktualniZastavka.Cas:HH:mm}</b>: " +
                                          $"{rod} [{novacek.IdOsoby}] ({vekStr}) si přisedl(a) na místo {nazev} ({popis}) k Osobě [{sousedId}], " +
                                          $"ačkoliv v voze bylo cca {pocetVolnychDvojsedacek} zcela volných dvojsedaček. " +
                                          $"<span style='color:orange'>(Narušení zóny)</span></li>");
                        }
                    }
                }
                // C) PREFERENCE STÁNÍ
                else if (novacek.Orientace == 0 && pocetVolnychSedadle > 10)
                {
                    // Zde nemáme přístup k objektu Pasazer (protože iterujeme Sedadla), takže pohlavi/věk je složitější získat.
                    // Pro jednoduchost to necháme bez detailů nebo bychom museli iterovat StojiciPasazeri.
                    sb.AppendLine($"<li>🧍 <b>{aktualniZastavka.Cas:HH:mm}</b>: " +
                                  $"Osoba [{novacek.IdOsoby}] zůstal(a) stát, i když je v voze {pocetVolnychSedadle} volných míst k sezení.</li>");
                }
            }
        }
        sb.AppendLine("</ul>");
        if (sb.Length < 60) return "<p><i>Žádné výrazné sociální jevy automaticky nedetekovány.</i></p>";
        return sb.ToString();
    }

    // --- POMOCNÉ METODY PRO ANALÝZU ---

    private string OdhadnoutVztah(List<Sedadlo> lide)
    {
        if (lide.Count == 2)
        {
            var p1 = lide[0];
            var p2 = lide[1];

            bool jeMuz1 = p1.Stav == StavSedadla.Muz;
            bool jeZena1 = p1.Stav == StavSedadla.Zena || p1.Stav == StavSedadla.ZenaKocarek;
            bool jeMuz2 = p2.Stav == StavSedadla.Muz;
            bool jeZena2 = p2.Stav == StavSedadla.Zena || p2.Stav == StavSedadla.ZenaKocarek;

            bool stejnePohlavi = p1.Stav == p2.Stav || (jeMuz1 && jeMuz2) || (jeZena1 && jeZena2);
            bool stejnaVekovaSkupina = p1.Vek == p2.Vek;

            bool maDite = p1.Vek == VekovaSkupina.Dite || p2.Vek == VekovaSkupina.Dite;

            if (maDite) return "Pravděpodobně příbuzní";

            if (!stejnePohlavi && stejnaVekovaSkupina)
            {
                if (p1.Vek == VekovaSkupina.Adolescent) return "Nejspíš pár (Adolescenti)";
                if (p1.Vek == VekovaSkupina.Senior) return "Nejspíš pár (Senioři)";
                return "Nejspíš pár";
            }

            if (stejnePohlavi && stejnaVekovaSkupina) return "Pravděpodobně přátelé";

            return "Pravděpodobně známí";
        }
        else if (lide.Count > 2)
        {
            if (lide.Any(x => x.Vek == VekovaSkupina.Dite)) return "Pravděpodobně rodina";
            return "Skupina";
        }
        return "Neznámý vztah";
    }

    private int SpocitatVolneDvojsedacky(List<Sedadlo> sedadla, TramvajConfig config)
    {
        int pocet = 0;
        var obsazenaMapa = new HashSet<string>();
        foreach (var s in sedadla) if (s.IdOsoby.HasValue && s.Orientace != 0) obsazenaMapa.Add($"{s.Radek},{s.Sloupec}");

        int idx = 0;
        for (int r = 0; r < config.PocetRad; r++)
        {
            for (int s = 0; s < config.PocetSloupcu; s++)
            {
                int kod = (idx < config.MapaData.Count) ? config.MapaData[idx] : 0;
                idx++;
                if (kod >= 1 && kod <= 4 && !obsazenaMapa.Contains($"{r},{s}"))
                {
                    if (s + 1 < config.PocetSloupcu)
                    {
                        int idxRight = (r * config.PocetSloupcu) + (s + 1);
                        if (idxRight < config.MapaData.Count)
                        {
                            int kodRight = config.MapaData[idxRight];
                            if (kodRight >= 1 && kodRight <= 4 && !obsazenaMapa.Contains($"{r},{s + 1}")) pocet++;
                        }
                    }
                }
            }
        }
        return pocet;
    }

    private List<List<int>> HledatSkupinyPodleSezeni(List<Sedadlo> lide)
    {
        var skupiny = new List<List<int>>();
        var zpracovani = new HashSet<int>();

        foreach (var osoba in lide)
        {
            if (zpracovani.Contains(osoba.IdOsoby.Value)) continue;
            if (osoba.Orientace == 0) continue;

            var sousede = lide.Where(iny =>
                iny.IdOsoby != osoba.IdOsoby &&
                iny.Orientace != 0 &&
                !zpracovani.Contains(iny.IdOsoby.Value) &&
                Math.Abs(iny.Radek - osoba.Radek) <= 1 &&
                Math.Abs(iny.Sloupec - osoba.Sloupec) <= 1
            ).ToList();

            if (sousede.Count > 0)
            {
                var novaSkupina = new List<int> { osoba.IdOsoby.Value };
                novaSkupina.AddRange(sousede.Select(x => x.IdOsoby.Value));
                skupiny.Add(novaSkupina);
                zpracovani.Add(osoba.IdOsoby.Value);
                foreach (var s in sousede) zpracovani.Add(s.IdOsoby.Value);
            }
        }
        return skupiny;
    }

    private bool MaSouseda(Sedadlo s, List<Sedadlo> vsechnaSedadla)
    {
        return vsechnaSedadla.Any(x => x.IdOsoby.HasValue && x.Orientace != 0 && x.IdOsoby != s.IdOsoby &&
                                       x.Radek == s.Radek && Math.Abs(x.Sloupec - s.Sloupec) == 1);
    }

    private int? ZiskejIdSouseda(Sedadlo s, List<Sedadlo> vsechnaSedadla)
    {
        var soused = vsechnaSedadla.FirstOrDefault(x => x.IdOsoby.HasValue && x.Orientace != 0 && x.IdOsoby != s.IdOsoby &&
                                       x.Radek == s.Radek && Math.Abs(x.Sloupec - s.Sloupec) == 1);
        return soused?.IdOsoby;
    }
}