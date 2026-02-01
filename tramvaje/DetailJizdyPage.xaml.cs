using System.Text.Json;
using Colors = Microsoft.Maui.Graphics.Colors;

namespace TramvajTracker;

public partial class DetailJizdyPage : ContentPage
{
    private Jizda _jizda;
    private int _index = 0;

    // Slovník pro rychlý přístup k tlačítkům v mapě (Radek,Sloupec -> Button)
    private Dictionary<string, Button> _mapaTlacitek = new Dictionary<string, Button>();

    public DetailJizdyPage(Jizda jizda)
    {
        InitializeComponent();
        _jizda = jizda;
        BindingContext = _jizda;

        LblNadpis.Text = $"{_jizda.Linka} ({_jizda.Vuz})";
        LblDatum.Text = _jizda.Datum.ToString("dd. MM. yyyy HH:mm");

        NačístMapuVozu();
    }

    private async void NačístMapuVozu()
    {
        // Načteme konfiguraci vozu (stejně jako v MainPage)
        string soubor = $"tram_{_jizda.Vuz.Replace(" ", "_")}.json";
        string cesta = Path.Combine(FileSystem.AppDataDirectory, soubor);

        if (File.Exists(cesta))
        {
            var json = await File.ReadAllTextAsync(cesta);
            var config = JsonSerializer.Deserialize<TramvajConfig>(json);
            if (config != null)
            {
                VykresliMrizku(config);
                // Po vykreslení zobrazíme první krok
                AktualizovatZobrazeni();
            }
        }
    }

    private void VykresliMrizku(TramvajConfig config)
    {
        PreviewGrid.Children.Clear();
        PreviewGrid.RowDefinitions.Clear();
        PreviewGrid.ColumnDefinitions.Clear();
        _mapaTlacitek.Clear();

        for (int i = 0; i < config.PocetRad; i++) PreviewGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        for (int i = 0; i < config.PocetSloupcu; i++) PreviewGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Star });

        int idx = 0;
        char oznaceniZony = 'A'; // Pro generování názvů zón v historii

        for (int r = 0; r < config.PocetRad; r++)
        {
            for (int s = 0; s < config.PocetSloupcu; s++)
            {
                int kod = (idx < config.MapaData.Count) ? config.MapaData[idx] : 0;
                idx++;

                View prvek;

                // Změna: Kód 0 (ulička/zóna) a 5 (spec. stání) nyní vykreslíme jako Button, abychom mohli zobrazit počet lidí
                if (kod == 0 || kod == 5)
                {
                    string nazev = kod == 5 ? "S" : GenerujNazevZony(ref oznaceniZony);
                    var btn = new Button
                    {
                        HeightRequest = 40,
                        WidthRequest = 40,
                        Padding = 0,
                        FontSize = 10,
                        BackgroundColor = Colors.Transparent,
                        BorderColor = Colors.LightGray,
                        BorderWidth = 1,
                        TextColor = Colors.Gray,
                        Text = nazev,
                        InputTransparent = true
                    };
                    _mapaTlacitek[$"{r},{s}"] = btn;
                    prvek = btn;
                }
                else if (kod == 9) // Dveře
                {
                    prvek = new BoxView { Color = Colors.LightGreen, WidthRequest = 10, HeightRequest = 40, HorizontalOptions = LayoutOptions.Center };
                }
                else if (kod == 7 || kod == 8) // Kloub / Schody
                {
                    prvek = new BoxView { Color = Colors.Gray, HeightRequest = 20, VerticalOptions = LayoutOptions.Center };
                }
                else // SEDADLO (1, 2, 3, 4)
                {
                    var btn = new Button
                    {
                        HeightRequest = 40,
                        WidthRequest = 40,
                        Padding = 0,
                        CornerRadius = 8,
                        BorderColor = Colors.Black,
                        BorderWidth = 1,
                        FontSize = 14,
                        FontAttributes = FontAttributes.Bold,
                        BackgroundColor = Colors.LightGray,
                        InputTransparent = true
                    };

                    _mapaTlacitek[$"{r},{s}"] = btn;
                    prvek = btn;
                }

                PreviewGrid.Add(prvek, s, r);
            }
        }
    }

    private string GenerujNazevZony(ref char pismeno)
    {
        string n = pismeno.ToString();
        pismeno++;
        if (pismeno > 'Z') pismeno = 'A';
        return n;
    }

    private void AktualizovatZobrazeni()
    {
        if (_jizda.Zastavky.Count == 0) return;

        // Ochrana indexu
        if (_index < 0) _index = 0;
        if (_index >= _jizda.Zastavky.Count) _index = _jizda.Zastavky.Count - 1;

        var zastavka = _jizda.Zastavky[_index];

        // 1. Texty
        LblAktualniZastavka.Text = zastavka.NazevZastavky;
        LblCas.Text = zastavka.Cas.ToString("HH:mm:ss");
        LblIndex.Text = $"{_index + 1} / {_jizda.Zastavky.Count}";

        // Zobrazení stojících
        LblStojici.Text = $"Stojících: {zastavka.PocetStojicich}";
        LblStojici.IsVisible = zastavka.PocetStojicich > 0;

        // Poznámka
        if (!string.IsNullOrWhiteSpace(zastavka.Poznamka))
        {
            LblPoznamka.Text = zastavka.Poznamka;
            FramePoznamka.IsVisible = true;
        }
        else
        {
            FramePoznamka.IsVisible = false;
        }

        // 2. Barvení sedadel A ZÓN

        // Reset (Sedadla šedá, Zóny průhledné)
        foreach (var kvp in _mapaTlacitek)
        {
            // Podle klíče poznáme, jestli to bylo sedadlo nebo zóna? 
            // V této zjednodušené verzi prostě resetujeme do "neobsazeno" stylu
            kvp.Value.BackgroundColor = Colors.Transparent;
            kvp.Value.BorderColor = Colors.LightGray;
            kvp.Value.BorderWidth = 1;
            kvp.Value.Text = ""; // Text resetujeme, doplníme níže
        }

        // Projdeme uložená obsazená sedadla
        foreach (var sedadlo in zastavka.ObsazenaSedadla)
        {
            string klic = $"{sedadlo.Radek},{sedadlo.Sloupec}";
            if (_mapaTlacitek.TryGetValue(klic, out Button btn))
            {
                if (sedadlo.Orientace != 0) // JE TO SEDADLO
                {
                    btn.BackgroundColor = sedadlo.Barva;
                    btn.BorderColor = sedadlo.BarvaRamce;
                    btn.BorderWidth = sedadlo.SirkaRamce;
                    btn.Text = sedadlo.PopisekUI;
                }
                else // JE TO ZÓNA STÁNÍ
                {
                    // V historii zobrazíme počet lidí v zóně
                    int pocet = sedadlo.StojiciPasazeri != null ? sedadlo.StojiciPasazeri.Count : sedadlo.PocetStojicichZde;

                    if (pocet > 0)
                    {
                        btn.Text = $"{sedadlo.Nazev}\n({pocet})";
                        btn.BackgroundColor = pocet > 3 ? Colors.Orange : Colors.LightYellow;
                        btn.BorderColor = Colors.Black;
                        btn.TextColor = Colors.Black;
                    }
                    else
                    {
                        btn.Text = sedadlo.Nazev;
                    }
                }
            }
        }

        // Stav tlačítek navigace
        BtnPrev.IsEnabled = _index > 0;
        BtnPrev.BackgroundColor = _index > 0 ? Colors.Gray : Colors.LightGray;

        BtnNext.IsEnabled = _index < _jizda.Zastavky.Count - 1;
        BtnNext.BackgroundColor = _index < _jizda.Zastavky.Count - 1 ? Colors.Black : Colors.LightGray;
    }

    private void OnPrevClicked(object sender, EventArgs e)
    {
        if (_index > 0)
        {
            _index--;
            AktualizovatZobrazeni();
        }
    }

    private void OnNextClicked(object sender, EventArgs e)
    {
        if (_index < _jizda.Zastavky.Count - 1)
        {
            _index++;
            AktualizovatZobrazeni();
        }
    }
}