using System.Text.Json;
using Colors = Microsoft.Maui.Graphics.Colors;

namespace TramvajTracker;

public partial class EditorPage : ContentPage
{
    private int[,] aktualniMapa;
    private int oznacenyRadek = -1;
    private int oznacenySloupec = -1;

    public EditorPage()
    {
        InitializeComponent();
        VykresliMrizku(5, 3);
        AktualizujStavTlacitek();
    }

    protected override void OnAppearing()
    {
        base.OnAppearing();
        NacistSeznamSouboru();
    }

    // =================================================================================
    // NOVÉ METODY: DUPLIKACE A MAZÁNÍ
    // =================================================================================

    private async void OnDuplikovatModelClicked(object sender, EventArgs e)
    {
        // 1. Kontrola výběru
        if (PickerEdit.SelectedIndex == -1 || PickerEdit.SelectedItem == null)
        {
            await DisplayAlert("Chyba", "Vyber model ze seznamu, který chceš zkopírovat.", "OK");
            return;
        }

        string stareJmeno = PickerEdit.SelectedItem.ToString();

        // 2. Dotaz na nové jméno
        string noveJmeno = await DisplayPromptAsync("Duplikovat", $"Zadej název kopie pro vůz '{stareJmeno}':", "OK", "Zrušit");

        if (string.IsNullOrWhiteSpace(noveJmeno)) return;

        string staraCesta = Path.Combine(FileSystem.AppDataDirectory, $"tram_{stareJmeno.Replace(" ", "_")}.json");
        string novaCesta = Path.Combine(FileSystem.AppDataDirectory, $"tram_{noveJmeno.Replace(" ", "_")}.json");

        // 3. Načtení, úprava a uložení
        if (File.Exists(staraCesta))
        {
            try
            {
                var json = await File.ReadAllTextAsync(staraCesta);
                var config = JsonSerializer.Deserialize<TramvajConfig>(json);

                if (config != null)
                {
                    config.Nazev = noveJmeno; // Aktualizovat název uvnitř objektu

                    await File.WriteAllTextAsync(novaCesta, JsonSerializer.Serialize(config));

                    // 4. Refresh UI
                    NacistSeznamSouboru();
                    await DisplayAlert("Hotovo", $"Vytvořena kopie: {noveJmeno}", "OK");
                }
            }
            catch (Exception ex)
            {
                await DisplayAlert("Chyba", $"Kopírování selhalo: {ex.Message}", "OK");
            }
        }
    }

    private async void OnSmazatModelClicked(object sender, EventArgs e)
    {
        if (PickerEdit.SelectedIndex == -1 || PickerEdit.SelectedItem == null)
        {
            await DisplayAlert("Info", "Není vybrán žádný model ke smazání.", "OK");
            return;
        }

        string jmeno = PickerEdit.SelectedItem.ToString();

        bool smazat = await DisplayAlert("Smazat?", $"Opravdu chceš trvale smazat vůz '{jmeno}'?", "ANO, SMAZAT", "Zrušit");
        if (!smazat) return;

        string cesta = Path.Combine(FileSystem.AppDataDirectory, $"tram_{jmeno.Replace(" ", "_")}.json");

        if (File.Exists(cesta))
        {
            try
            {
                File.Delete(cesta);

                // Reset editoru a seznamu
                OnResetClicked(this, EventArgs.Empty);
                NacistSeznamSouboru();

                await DisplayAlert("Hotovo", "Model byl smazán.", "OK");
            }
            catch (Exception ex)
            {
                await DisplayAlert("Chyba", $"Nepodařilo se smazat soubor: {ex.Message}", "OK");
            }
        }
    }

    // =================================================================================
    // HLAVNÍ LOGIKA EDITORU (GRID, KLIKÁNÍ, KRESLENÍ)
    // =================================================================================

    private void OnRezimChanged(object sender, CheckedChangedEventArgs e)
    {
        AktualizujStavTlacitek();
        oznacenyRadek = -1; oznacenySloupec = -1;
        VykresliEditor();
    }

    private void AktualizujStavTlacitek()
    {
        var radioMrizka = this.FindByName<RadioButton>("RadioMrizka");
        bool jeRezimMrizky = radioMrizka != null && radioMrizka.IsChecked;

        if (ToolsGrid != null) ToolsGrid.IsVisible = jeRezimMrizky;
        if (LblInfoEdit != null) LblInfoEdit.Text = jeRezimMrizky ? "Režim Mřížky: Označ buňku a přidej/uber řádky" : "Režim Obsahu: Klikni na buňku pro změnu typu";
    }

    private async void OnBunkaClicked(object sender, EventArgs e)
    {
        var btn = (Button)sender;
        var bod = (Point)btn.BindingContext;
        int r = (int)bod.X, s = (int)bod.Y;
        var radioMrizka = this.FindByName<RadioButton>("RadioMrizka");

        if (radioMrizka != null && radioMrizka.IsChecked)
        {
            // Režim mřížky -> pouze označujeme pro přidání/odebrání řádků
            oznacenyRadek = r; oznacenySloupec = s;
            VykresliEditor();
        }
        else
        {
            // Režim obsahu -> měníme typ sedadla/objektu
            string akce = await DisplayActionSheet("Vyber prvek", "Zrušit", null,
                "Ulička (Prázdné)",
                "Sedadlo ▲ (Směr jízdy)",
                "Sedadlo ▼ (Proti směru)",
                "Sedadlo ◀ (Bokem)",
                "Sedadlo ▶ (Bokem)",
                "Zóna stání (S)",
                "Dveře (||)",
                "Schody",
                "Kloub");

            int novyKod = -1;

            switch (akce)
            {
                case "Ulička (Prázdné)": novyKod = 0; break;
                case "Sedadlo ▲ (Směr jízdy)": novyKod = 1; break;
                case "Sedadlo ▼ (Proti směru)": novyKod = 2; break;
                case "Sedadlo ◀ (Bokem)": novyKod = 3; break;
                case "Sedadlo ▶ (Bokem)": novyKod = 4; break;
                case "Zóna stání (S)": novyKod = 5; break;
                case "Dveře (||)": novyKod = 9; break;
                case "Schody": novyKod = 8; break;
                case "Kloub": novyKod = 7; break;
            }

            if (novyKod != -1)
            {
                aktualniMapa[r, s] = novyKod;
                VykresliEditor();
            }
        }
    }

    private void VykresliEditor()
    {
        EditorGrid.Children.Clear(); EditorGrid.RowDefinitions.Clear(); EditorGrid.ColumnDefinitions.Clear();
        int rows = aktualniMapa.GetLength(0), cols = aktualniMapa.GetLength(1);
        for (int i = 0; i < rows; i++) EditorGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        for (int i = 0; i < cols; i++) EditorGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Star });

        var radioMrizka = this.FindByName<RadioButton>("RadioMrizka");
        bool selectionMode = radioMrizka != null && radioMrizka.IsChecked;

        for (int r = 0; r < rows; r++)
        {
            for (int s = 0; s < cols; s++)
            {
                int kod = aktualniMapa[r, s];
                var btn = new Button
                {
                    HeightRequest = 45,
                    WidthRequest = 45,
                    CornerRadius = 5,
                    BorderWidth = 1,
                    Padding = 0,
                    FontSize = 18,
                    FontAttributes = FontAttributes.Bold,
                    BindingContext = new Point(r, s),
                    TextColor = Colors.White
                };

                Color barva = Colors.Transparent;
                string text = "";

                switch (kod)
                {
                    case 0: text = ""; btn.SetAppThemeColor(Button.BackgroundColorProperty, Color.FromArgb("#F5F5F5"), Color.FromArgb("#333333")); break;
                    case 1: text = "▲"; barva = Colors.CornflowerBlue; break;
                    case 2: text = "▼"; barva = Colors.CornflowerBlue; break;
                    case 3: text = "◀"; barva = Colors.CornflowerBlue; break;
                    case 4: text = "▶"; barva = Colors.CornflowerBlue; break;
                    case 5: text = "S"; barva = Colors.Transparent; btn.TextColor = Colors.Gray; btn.BorderColor = Colors.Gray; break; // Stání
                    case 9: text = "||"; barva = Colors.LightGreen; btn.TextColor = Colors.Black; break;
                    case 8: text = "Sch"; barva = Colors.IndianRed; btn.FontSize = 10; break;
                    case 7: text = "KL"; barva = Colors.DarkSlateGray; break;
                }

                if (kod != 0 && kod != 5) btn.BackgroundColor = barva;
                btn.Text = text;

                // Zvýraznění výběru v režimu Mřížka
                if (selectionMode && r == oznacenyRadek && s == oznacenySloupec)
                {
                    btn.BorderColor = Colors.OrangeRed;
                    btn.BorderWidth = 3;
                }
                else
                {
                    btn.BorderColor = Colors.Gray;
                }

                btn.Clicked += OnBunkaClicked;
                EditorGrid.Add(btn, s, r);
            }
        }
    }

    private void VykresliMrizku(int rows, int cols)
    {
        aktualniMapa = new int[rows, cols];
        VykresliEditor();
    }

    // --- MANIPULACE S MATICÍ (PŘIDAT/UBRAT) ---
    private void OnVlozitRadek(object sender, EventArgs e) { ZmenitMatici(true, true, (oznacenyRadek != -1 ? oznacenyRadek : aktualniMapa.GetLength(0) - 1) + 1); }
    private void OnVlozitSloupec(object sender, EventArgs e) { ZmenitMatici(false, true, (oznacenySloupec != -1 ? oznacenySloupec : aktualniMapa.GetLength(1) - 1) + 1); }
    private void OnSmazatRadek(object sender, EventArgs e) { if (oznacenyRadek != -1) { ZmenitMatici(true, false, oznacenyRadek); oznacenyRadek = -1; } }
    private void OnSmazatSloupec(object sender, EventArgs e) { if (oznacenySloupec != -1) { ZmenitMatici(false, false, oznacenySloupec); oznacenySloupec = -1; } }

    private void ZmenitMatici(bool isRow, bool isInsert, int index)
    {
        int oldR = aktualniMapa.GetLength(0), oldC = aktualniMapa.GetLength(1);
        int newR = isRow ? (isInsert ? oldR + 1 : oldR - 1) : oldR;
        int newC = !isRow ? (isInsert ? oldC + 1 : oldC - 1) : oldC;

        if (newR < 1 || newC < 1) return; // Nemůžeme mít 0 řádků/sloupců

        int[,] novaMapa = new int[newR, newC];
        for (int r = 0; r < newR; r++)
        {
            for (int s = 0; s < newC; s++)
            {
                int srcR = r, srcS = s;
                if (isRow) { if (isInsert) { if (r == index) continue; if (r > index) srcR--; } else { if (r >= index) srcR++; } }
                else { if (isInsert) { if (s == index) continue; if (s > index) srcS--; } else { if (s >= index) srcS++; } }

                // Ochrana proti indexu mimo pole při mazání
                if (srcR < oldR && srcS < oldC)
                    novaMapa[r, s] = aktualniMapa[srcR, srcS];
            }
        }
        aktualniMapa = novaMapa;
        VykresliEditor();
    }

    // =================================================================================
    // NAČÍTÁNÍ A UKLÁDÁNÍ (SOUBOROVÉ OPERACE)
    // =================================================================================

    private void NacistSeznamSouboru()
    {
        if (!Directory.Exists(FileSystem.AppDataDirectory)) return;
        var soubory = Directory.GetFiles(FileSystem.AppDataDirectory, "tram_*.json");
        PickerEdit.Items.Clear();
        foreach (var cesta in soubory)
            PickerEdit.Items.Add(Path.GetFileName(cesta).Replace("tram_", "").Replace(".json", "").Replace("_", " "));
    }

    private async void OnUlozitClicked(object sender, EventArgs e)
    {
        if (aktualniMapa == null) return;

        // Vytvoření konfiguračního objektu
        var config = new TramvajConfig { Nazev = EntryNazev.Text, PocetRad = aktualniMapa.GetLength(0), PocetSloupcu = aktualniMapa.GetLength(1) };
        for (int r = 0; r < config.PocetRad; r++)
            for (int s = 0; s < config.PocetSloupcu; s++)
                config.MapaData.Add(aktualniMapa[r, s]);

        // Uložení do JSON
        string nazevSouboru = $"tram_{config.Nazev.Replace(" ", "_").Replace("/", "-")}.json";
        await File.WriteAllTextAsync(Path.Combine(FileSystem.AppDataDirectory, nazevSouboru), JsonSerializer.Serialize(config));

        NacistSeznamSouboru();
        await DisplayAlert("Uloženo", "Model byl úspěšně uložen.", "OK");
    }

    private void OnResetClicked(object sender, EventArgs e)
    {
        VykresliMrizku(5, 3);
        EntryNazev.Text = "Nová Tramvaj";
        PickerEdit.SelectedIndex = -1;
    }

    private async void OnEditTramvajSelected(object sender, EventArgs e)
    {
        if (PickerEdit.SelectedIndex == -1) return;

        string nazev = PickerEdit.Items[PickerEdit.SelectedIndex];
        string c = Path.Combine(FileSystem.AppDataDirectory, $"tram_{nazev.Replace(" ", "_")}.json");

        if (File.Exists(c))
        {
            try
            {
                var conf = JsonSerializer.Deserialize<TramvajConfig>(await File.ReadAllTextAsync(c));
                if (conf != null)
                {
                    EntryNazev.Text = conf.Nazev;
                    aktualniMapa = new int[conf.PocetRad, conf.PocetSloupcu];
                    int idx = 0;
                    for (int r = 0; r < conf.PocetRad; r++)
                        for (int s = 0; s < conf.PocetSloupcu; s++)
                            if (idx < conf.MapaData.Count) aktualniMapa[r, s] = conf.MapaData[idx++];

                    VykresliEditor();
                }
            }
            catch
            {
                // Ignorujeme chyby při načítání vadného JSONu
            }
        }
    }
}