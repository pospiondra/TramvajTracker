using System.Text;
using System.Text.Json;

namespace TramvajTracker;

public partial class SettingsPage : ContentPage
{
    // Statická proměnná - drží hodnotu dokud se aplikace neukončí/nerestartuje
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
        string path = Path.Combine(FileSystem.AppDataDirectory, "historie_jizd.json");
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

        // --- PŘÍPRAVA DAT (PARSOVÁNÍ LINKY) PRO HLAVIČKU I NÁZEV SOUBORU ---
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

        // --- ZAČÁTEK GENERUJ HTML ---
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

        // VÝPIS HLAVIČKY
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
        var listDveriProMapovani = new Dictionary<string, string>();
        char oznaceniDveri = 'α';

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
                        if (listDveriProMapovani.ContainsKey($"{r},{s - 1}")) nazev = listDveriProMapovani[$"{r},{s - 1}"];
                        else if (listDveriProMapovani.ContainsKey($"{r - 1},{s}")) nazev = listDveriProMapovani[$"{r - 1},{s}"];
                        if (nazev == null) { nazev = oznaceniDveri.ToString(); oznaceniDveri++; }
                        listDveriProMapovani[$"{r},{s}"] = nazev;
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
                    content = listDveriProMapovani.ContainsKey($"{r},{s}") ? listDveriProMapovani[$"{r},{s}"] : "";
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

        // --- VYTVOŘENÍ NÁZVU SOUBORU PODLE ZADÁNÍ ---
        // Příklad: Report 1 - Linka 1 směr Slovany 31.1. 15-42.html
        // Poznámka: Čas je s pomlčkou, protože dvojtečka není v názvu souboru povolena.

        string sanitizedSmer = string.Join("_", smerLinky.Split(Path.GetInvalidFileNameChars())); // Pro jistotu
        string casFileName = jizda.Datum.ToString("d.M. H-mm"); // 31.1. 15-42

        string fileName = $"Report {_cisloReportuRelace} - Linka {cisloLinky} směr {sanitizedSmer} {casFileName}.html";

        // Zvýšení počítadla pro příští report v této relaci
        _cisloReportuRelace++;

        string filePath = Path.Combine(FileSystem.CacheDirectory, fileName);
        await File.WriteAllTextAsync(filePath, sb.ToString());

        await Share.RequestAsync(new ShareFileRequest
        {
            Title = Path.GetFileNameWithoutExtension(fileName), // Název, který se ukáže při sdílení
            File = new ShareFile(filePath)
        });
    }

    // =================================================================================
    // LOGIKA PRO HLEDÁNÍ ZMĚN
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
        string cesta = Path.Combine(FileSystem.AppDataDirectory, soubor);
        if (!File.Exists(cesta)) return null;
        try { return JsonSerializer.Deserialize<TramvajConfig>(await File.ReadAllTextAsync(cesta)); } catch { return null; }
    }

    private FilePickerFileType GetJsonFileType()
    {
        return new FilePickerFileType(new Dictionary<DevicePlatform, IEnumerable<string>>
        {
            { DevicePlatform.iOS, new[] { "public.json" } },
            { DevicePlatform.Android, new[] { "application/json" } },
            { DevicePlatform.WinUI, new[] { ".json" } },
            { DevicePlatform.Tizen, new[] { "*/*" } },
            { DevicePlatform.macOS, new[] { "public.json" } }
        });
    }

    private async void OnExportModely(object sender, EventArgs e)
    {
        var data = new List<string>();
        var soubory = Directory.GetFiles(FileSystem.AppDataDirectory, "tram_*.json");
        foreach (var s in soubory) data.Add(await File.ReadAllTextAsync(s));

        string json = JsonSerializer.Serialize(data);
        string fileName = $"Export_Modely_{DateTime.Now:yyyyMMdd_HHmm}.json";
        string exportPath = Path.Combine(FileSystem.CacheDirectory, fileName);

        await File.WriteAllTextAsync(exportPath, json);
        await Share.RequestAsync(new ShareFileRequest { Title = "Export Modelů", File = new ShareFile(exportPath) });
    }

    private async void OnExportHistorie(object sender, EventArgs e)
    {
        string path = Path.Combine(FileSystem.AppDataDirectory, "historie_jizd.json");
        if (File.Exists(path))
        {
            string json = await File.ReadAllTextAsync(path);
            string fileName = $"Export_Historie_{DateTime.Now:yyyyMMdd_HHmm}.json";
            string exportPath = Path.Combine(FileSystem.CacheDirectory, fileName);

            await File.WriteAllTextAsync(exportPath, json);
            await Share.RequestAsync(new ShareFileRequest { Title = "Export Historie", File = new ShareFile(exportPath) });
        }
        else await DisplayAlert("Info", "Historie je prázdná.", "OK");
    }

    private async void OnImportModely(object sender, EventArgs e)
    {
        try
        {
            var result = await FilePicker.Default.PickAsync(new PickOptions
            {
                PickerTitle = "Vyber soubor s modely (.json)",
                FileTypes = GetJsonFileType()
            });

            if (result != null)
            {
                if (!await DisplayAlert("Import", $"Načíst modely ze souboru {result.FileName}? Stávající modely se stejným názvem budou přepsány.", "Ano", "Ne")) return;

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
                            await File.WriteAllTextAsync(Path.Combine(FileSystem.AppDataDirectory, fileName), m);
                        }
                    }
                    await DisplayAlert("Hotovo", "Modely byly úspěšně importovány.", "OK");
                }
            }
        }
        catch (Exception ex)
        {
            await DisplayAlert("Chyba", $"Nepodařilo se načíst soubor: {ex.Message}", "OK");
        }
    }

    private async void OnImportHistorie(object sender, EventArgs e)
    {
        try
        {
            var result = await FilePicker.Default.PickAsync(new PickOptions
            {
                PickerTitle = "Vyber soubor historie (.json)",
                FileTypes = GetJsonFileType()
            });

            if (result != null)
            {
                if (!await DisplayAlert("Import", $"Načíst historii ze souboru {result.FileName}? Současná historie bude přepsána!", "Ano", "Ne")) return;

                using var stream = await result.OpenReadAsync();
                using var reader = new StreamReader(stream);
                string json = await reader.ReadToEndAsync();

                await File.WriteAllTextAsync(Path.Combine(FileSystem.AppDataDirectory, "historie_jizd.json"), json);

                await DisplayAlert("Hotovo", "Historie byla importována.", "OK");
                NacistSeznamJizd();
            }
        }
        catch (Exception ex)
        {
            await DisplayAlert("Chyba", $"Nepodařilo se načíst soubor: {ex.Message}", "OK");
        }
    }
}