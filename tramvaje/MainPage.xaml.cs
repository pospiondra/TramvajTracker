using System.Text.Json;
using Colors = Microsoft.Maui.Graphics.Colors;

namespace TramvajTracker;

public partial class MainPage : ContentPage
{
    // ========================================================================================
    // KONFIGURACE A STAVOVÉ PROMĚNNÉ
    // ========================================================================================

    private string TempFilePath => Path.Combine(FileSystem.AppDataDirectory, "temp_recovery_jizda.json");

    private Dictionary<Button, Sedadlo> vazbaTlacitek = new Dictionary<Button, Sedadlo>();
    private Dictionary<string, Button> tlacitkaDveri = new Dictionary<string, Button>();

    private Jizda aktualniJizda = new Jizda();
    private List<string> seznamZastavekLinky = new List<string>();
    private int indexAktualniZastavky = 0;
    private bool jeNaCeste = false;

    private VekovaSkupina aktualniRezimVeku = VekovaSkupina.Dospely;
    private int pocetStojicich = 0; // Manuální počítadlo
    private string vybraneDvere = "α";

    // STAV PRO PŘESAZOVÁNÍ
    private bool jeRezimPresazovani = false;
    private Sedadlo? zdrojoveSedadloPresunu = null;
    private Button? tlacitkoZdrojPresunu = null;
    private Pasazer? _prenasenyPasazer = null;

    public MainPage()
    {
        InitializeComponent();
        NacistSeznamVozu();
        NaplnitPickerLinek();
        UpdateAgeButtonsUI();
    }

    protected override void OnAppearing()
    {
        base.OnAppearing();
        ZkusitObnovitJizdu();
    }

    // ========================================================================================
    // 1. KLIKÁNÍ A INTERAKCE
    // ========================================================================================

    private async void OnSedadloClicked(object sender, EventArgs e)
    {
        if (sender is Button btn && vazbaTlacitek.TryGetValue(btn, out Sedadlo sedadlo))
        {
            // --- A) REŽIM PŘESAZOVÁNÍ (Má přednost) ---
            if (jeRezimPresazovani)
            {
                if (zdrojoveSedadloPresunu == null)
                {
                    // VÝBĚR ZDROJE
                    if (sedadlo.Orientace == 0) // Zóna
                    {
                        if (sedadlo.StojiciPasazeri.Count == 0) { await DisplayAlert("Chyba", "Zóna je prázdná.", "OK"); return; }
                        Pasazer vybrany = null;
                        if (sedadlo.StojiciPasazeri.Count == 1) vybrany = sedadlo.StojiciPasazeri[0];
                        else
                        {
                            var options = sedadlo.StojiciPasazeri.Select(p => FormatPasazerInfo(p)).ToArray();
                            string result = await DisplayActionSheet("Kdo si přesedá?", "Zrušit", null, options);
                            if (string.IsNullOrEmpty(result) || result == "Zrušit") return;
                            int index = Array.IndexOf(options, result);
                            if (index >= 0) vybrany = sedadlo.StojiciPasazeri[index];
                        }
                        if (vybrany != null) { _prenasenyPasazer = vybrany; OznacitZdroj(btn, sedadlo); }
                    }
                    else // Sedadlo
                    {
                        if (sedadlo.Stav == StavSedadla.Prazdne) { await DisplayAlert("Chyba", "Vyber obsazené sedadlo.", "OK"); return; }
                        _prenasenyPasazer = null;
                        OznacitZdroj(btn, sedadlo);
                    }
                    return;
                }
                else
                {
                    // VÝBĚR CÍLE
                    if (btn == tlacitkoZdrojPresunu) { ZrusitVyberZdroje(); return; }

                    bool jePlneSedadlo = (sedadlo.Orientace != 0 && sedadlo.Stav != StavSedadla.Prazdne);
                    if (jePlneSedadlo) { ZrusitVyberZdroje(); _prenasenyPasazer = null; OznacitZdroj(btn, sedadlo); return; }

                    ProvestPresun(btn, sedadlo);
                    return;
                }
            }

            // --- B) BĚŽNÁ INTERAKCE (Menu pro všechny) ---
            if (sedadlo.Orientace == 0)
            {
                ObslouzitZonuStani(btn, sedadlo);
            }
            else
            {
                ObslouzitSedadloMenu(btn, sedadlo);
            }
        }
    }

    private async void ObslouzitSedadloMenu(Button btn, Sedadlo sedadlo)
    {
        string vekLabel = aktualniRezimVeku.ToString();
        string title = $"Sedadlo {sedadlo.Nazev}";

        string action = await DisplayActionSheet(title, "Zrušit", null,
            $"+ Muž ({vekLabel})",
            $"+ Žena ({vekLabel})",
            $"+ Já (Datař)",
            "Vyprázdnit sedadlo");

        if (string.IsNullOrEmpty(action) || action == "Zrušit") return;

        if (action == "Vyprázdnit sedadlo")
        {
            sedadlo.Stav = StavSedadla.Prazdne;
            sedadlo.IdOsoby = null;
            sedadlo.VstupniDvere = "?";
            ObnovitIkonuSedadla(btn, sedadlo);
        }
        else
        {
            if (sedadlo.Stav == StavSedadla.Prazdne || sedadlo.IdOsoby == null)
            {
                aktualniJizda.PocitadloOsob++;
                sedadlo.IdOsoby = aktualniJizda.PocitadloOsob;
                sedadlo.VstupniDvere = vybraneDvere;
            }

            sedadlo.Vek = aktualniRezimVeku;

            if (action.StartsWith("+ Muž")) sedadlo.Stav = StavSedadla.Muz;
            else if (action.StartsWith("+ Žena")) sedadlo.Stav = StavSedadla.Zena;
            else if (action.StartsWith("+ Já")) sedadlo.Stav = StavSedadla.Ja;

            ObnovitIkonuSedadla(btn, sedadlo);
            btn.Text = sedadlo.PopisekUI;
        }

        btn.BackgroundColor = sedadlo.Barva;
        btn.BorderColor = sedadlo.BarvaRamce;
        btn.BorderWidth = sedadlo.SirkaRamce;

        await UlozitTempJizdu();
    }

    private async void ObslouzitZonuStani(Button btn, Sedadlo sedadlo)
    {
        string info = $"Zóna {sedadlo.Nazev} (Obsazeno: {sedadlo.StojiciPasazeri.Count})";
        string vekLabel = aktualniRezimVeku.ToString();

        var akce = new List<string> {
            $"+ Muž ({vekLabel})",
            $"+ Žena ({vekLabel})",
            $"+ Žena s kočárkem",
            $"+ Já (Datař)"
        };

        if (sedadlo.StojiciPasazeri.Count > 0)
        {
            akce.Add("Odebrat osobu (Vybrat)");
            akce.Add("Vyčistit zónu");
        }

        string action = await DisplayActionSheet(info, "Zrušit", null, akce.ToArray());

        if (string.IsNullOrEmpty(action) || action == "Zrušit") return;

        if (action.StartsWith("+ Muž"))
        {
            aktualniJizda.PocitadloOsob++;
            sedadlo.StojiciPasazeri.Add(new Pasazer { Pohlavi = StavSedadla.Muz, Vek = aktualniRezimVeku, IdOsoby = aktualniJizda.PocitadloOsob });
        }
        else if (action.StartsWith("+ Žena"))
        {
            aktualniJizda.PocitadloOsob++;
            sedadlo.StojiciPasazeri.Add(new Pasazer { Pohlavi = StavSedadla.Zena, Vek = aktualniRezimVeku, IdOsoby = aktualniJizda.PocitadloOsob });
        }
        else if (action == "+ Žena s kočárkem")
        {
            aktualniJizda.PocitadloOsob++;
            sedadlo.StojiciPasazeri.Add(new Pasazer { Pohlavi = StavSedadla.ZenaKocarek, Vek = VekovaSkupina.Dospely, IdOsoby = aktualniJizda.PocitadloOsob });
        }
        else if (action.StartsWith("+ Já"))
        {
            aktualniJizda.PocitadloOsob++;
            sedadlo.StojiciPasazeri.Add(new Pasazer { Pohlavi = StavSedadla.Ja, Vek = VekovaSkupina.Dospely, IdOsoby = aktualniJizda.PocitadloOsob });
        }
        else if (action == "Odebrat osobu (Vybrat)")
        {
            var seznamLidi = sedadlo.StojiciPasazeri.Select(p => FormatPasazerInfo(p)).ToArray();
            string kohoVyhodit = await DisplayActionSheet("Kdo vystupuje?", "Zrušit", null, seznamLidi);

            if (!string.IsNullOrEmpty(kohoVyhodit) && kohoVyhodit != "Zrušit")
            {
                int idx = Array.IndexOf(seznamLidi, kohoVyhodit);
                if (idx >= 0 && idx < sedadlo.StojiciPasazeri.Count)
                {
                    sedadlo.StojiciPasazeri.RemoveAt(idx);
                }
            }
        }
        else if (action == "Vyčistit zónu")
        {
            sedadlo.StojiciPasazeri.Clear();
        }

        sedadlo.PocetStojicichZde = sedadlo.StojiciPasazeri.Count;
        AktualizujVzhledZony(btn, sedadlo);
        AktualizovatCelkovyPocetStojicich();

        await UlozitTempJizdu();
    }

    private string FormatPasazerInfo(Pasazer p)
    {
        string pohlavi = PrelozStav(p.Pohlavi);
        return $"{pohlavi} ({p.Vek}) [ID:{p.IdOsoby}]";
    }

    // ========================================================================================
    // 2. LOGIKA PŘESUNU A OSTATNÍ
    // ========================================================================================

    private void OznacitZdroj(Button btn, Sedadlo sedadlo)
    {
        zdrojoveSedadloPresunu = sedadlo;
        tlacitkoZdrojPresunu = btn;
        btn.BackgroundColor = Colors.Yellow;
        btn.BorderColor = Colors.Red;
        btn.BorderWidth = 3;
        BtnPresadit.Text = "VYBER CÍL";
    }

    private void ZrusitVyberZdroje()
    {
        if (tlacitkoZdrojPresunu != null && zdrojoveSedadloPresunu != null)
        {
            if (zdrojoveSedadloPresunu.Orientace == 0) AktualizujVzhledZony(tlacitkoZdrojPresunu, zdrojoveSedadloPresunu);
            else
            {
                tlacitkoZdrojPresunu.BackgroundColor = zdrojoveSedadloPresunu.Barva;
                tlacitkoZdrojPresunu.BorderColor = zdrojoveSedadloPresunu.BarvaRamce;
                tlacitkoZdrojPresunu.BorderWidth = zdrojoveSedadloPresunu.SirkaRamce;
            }
        }
        zdrojoveSedadloPresunu = null;
        tlacitkoZdrojPresunu = null;
        _prenasenyPasazer = null;
        BtnPresadit.Text = "VYBER OSOBU";
    }

    private async void ProvestPresun(Button cilBtn, Sedadlo cilSedadlo)
    {
        Pasazer dataOsoby = null;
        string vstupniDvere = "?";

        if (_prenasenyPasazer != null)
        {
            dataOsoby = _prenasenyPasazer;
            zdrojoveSedadloPresunu.StojiciPasazeri.Remove(_prenasenyPasazer);
        }
        else
        {
            dataOsoby = new Pasazer
            {
                Pohlavi = zdrojoveSedadloPresunu.Stav,
                Vek = zdrojoveSedadloPresunu.Vek,
                IdOsoby = zdrojoveSedadloPresunu.IdOsoby
            };
            vstupniDvere = zdrojoveSedadloPresunu.VstupniDvere;
            zdrojoveSedadloPresunu.Stav = StavSedadla.Prazdne;
            zdrojoveSedadloPresunu.IdOsoby = null;
            zdrojoveSedadloPresunu.VstupniDvere = "?";
        }

        if (cilSedadlo.Orientace == 0)
        {
            cilSedadlo.StojiciPasazeri.Add(dataOsoby);
        }
        else
        {
            cilSedadlo.Stav = dataOsoby.Pohlavi;
            cilSedadlo.Vek = dataOsoby.Vek;
            if (dataOsoby.IdOsoby == null)
            {
                aktualniJizda.PocitadloOsob++;
                dataOsoby.IdOsoby = aktualniJizda.PocitadloOsob;
            }
            cilSedadlo.IdOsoby = dataOsoby.IdOsoby;
            cilSedadlo.VstupniDvere = vstupniDvere;
        }

        // Aktualizace zdroje
        if (zdrojoveSedadloPresunu.Orientace == 0) AktualizujVzhledZony(tlacitkoZdrojPresunu, zdrojoveSedadloPresunu);
        else
        {
            ObnovitIkonuSedadla(tlacitkoZdrojPresunu, zdrojoveSedadloPresunu);
            tlacitkoZdrojPresunu.BackgroundColor = zdrojoveSedadloPresunu.Barva;
            tlacitkoZdrojPresunu.BorderColor = Colors.Black;
            tlacitkoZdrojPresunu.BorderWidth = 1;
        }

        // Aktualizace cíle
        if (cilSedadlo.Orientace == 0) AktualizujVzhledZony(cilBtn, cilSedadlo);
        else
        {
            cilBtn.Text = cilSedadlo.PopisekUI;
            cilBtn.BackgroundColor = cilSedadlo.Barva;
            cilBtn.BorderColor = cilSedadlo.BarvaRamce;
            cilBtn.BorderWidth = cilSedadlo.SirkaRamce;
        }

        jeRezimPresazovani = false;
        _prenasenyPasazer = null;
        zdrojoveSedadloPresunu = null;
        tlacitkoZdrojPresunu = null;
        BtnPresadit.Text = "PŘESADIT";
        BtnPresadit.BackgroundColor = Color.FromArgb("#333");
        BtnPresadit.TextColor = Colors.White;

        AktualizovatCelkovyPocetStojicich();

        await UlozitTempJizdu();
    }

    private void AktualizujVzhledZony(Button btn, Sedadlo s)
    {
        bool isTablet = DeviceInfo.Idiom == DeviceIdiom.Tablet;
        double fontSizeNormal = isTablet ? 16 : 10;

        bool isDark = App.Current.RequestedTheme == AppTheme.Dark;
        Color textColorDimmed = isDark ? Colors.LightGray : Colors.Gray;

        int pocet = s.StojiciPasazeri.Count;
        if (pocet > 0)
        {
            btn.Text = $"{s.Nazev}\n({pocet})";
            btn.FontSize = fontSizeNormal;
            btn.BackgroundColor = pocet > 3 ? Colors.Orange : Colors.LightYellow;
            btn.TextColor = Colors.Black; // Na žluté/oranžové je černá čitelná
            btn.BorderColor = Colors.Black;
            btn.BorderWidth = 1;
        }
        else
        {
            btn.Text = s.Nazev;
            btn.FontSize = fontSizeNormal;
            btn.BackgroundColor = Colors.Transparent;
            btn.TextColor = textColorDimmed;
            btn.BorderColor = textColorDimmed;
            btn.BorderWidth = 1;
        }
    }

    private void ObnovitIkonuSedadla(Button btn, Sedadlo s)
    {
        if (s.Orientace == 0) return;
        switch (s.Orientace) { case 1: btn.Text = "▲"; break; case 2: btn.Text = "▼"; break; case 3: btn.Text = "◀"; break; case 4: btn.Text = "▶"; break; default: btn.Text = ""; break; }
    }

    private string PrelozStav(StavSedadla stav) => stav switch
    {
        StavSedadla.Muz => "Muž",
        StavSedadla.Zena => "Žena",
        StavSedadla.ZenaKocarek => "Žena s kočárkem",
        StavSedadla.Ja => "JÁ (Datař)",
        _ => "Někdo"
    };

    private void AktualizovatCelkovyPocetStojicich()
    {
        int celkemVZonach = vazbaTlacitek.Values.Sum(s => s.StojiciPasazeri.Count);
        int celkem = pocetStojicich + celkemVZonach;
        LblPocetStojicich.Text = celkem.ToString();
    }

    // ========================================================================================
    // 3. HLAVNÍ AKCE JÍZDY
    // ========================================================================================

    private async void OnAkceClicked(object sender, EventArgs e)
    {
        if (indexAktualniZastavky >= seznamZastavekLinky.Count) { await UkoncitJizdu(); return; }

        if (!jeNaCeste)
        {
            UlozitZaznam(seznamZastavekLinky[indexAktualniZastavky]);
            if (indexAktualniZastavky >= seznamZastavekLinky.Count - 1) { await UkoncitJizdu(); return; }
            jeNaCeste = true;
        }
        else
        {
            UlozitZaznam($"➝ Jízda ({seznamZastavekLinky[indexAktualniZastavky]} ➜ {seznamZastavekLinky[indexAktualniZastavky + 1]})");
            indexAktualniZastavky++;
            jeNaCeste = false;
        }

        AktualizovatInfoPanel();
        await UlozitTempJizdu();
    }

    private void UlozitZaznam(string nazevZastavky)
    {
        var obsazena = vazbaTlacitek.Values.Where(s => s.Stav != StavSedadla.Prazdne || s.PocetStojicichZde > 0 || s.StojiciPasazeri.Count > 0)
            .Select(s => new Sedadlo
            {
                Radek = s.Radek,
                Sloupec = s.Sloupec,
                Stav = s.Stav,
                Vek = s.Vek,
                IdOsoby = s.IdOsoby,
                VstupniDvere = s.VstupniDvere,
                Orientace = s.Orientace,
                PocetStojicichZde = s.PocetStojicichZde,
                StojiciPasazeri = new List<Pasazer>(s.StojiciPasazeri),
                Nazev = s.Nazev
            }).ToList();

        aktualniJizda.Zastavky.Add(new ZaznamZastavky
        {
            NazevZastavky = nazevZastavky,
            Cas = DateTime.Now,
            ObsazenaSedadla = obsazena,
            Poznamka = EntryPoznamka.Text ?? "",
            PocetStojicich = int.Parse(LblPocetStojicich.Text)
        });
        EntryPoznamka.Text = string.Empty;
    }

    private async void OnStartJizdyClicked(object sender, EventArgs e)
    {
        if (PickerVuzStart.SelectedIndex == -1 || PickerLinka.SelectedIndex == -1 || PickerStartZastavka.SelectedIndex == -1)
        {
            await DisplayAlert("Chyba", "Vyplň všechna pole.", "OK"); return;
        }

        string nazevVozu = PickerVuzStart.Items[PickerVuzStart.SelectedIndex];
        string vybranaLinka = PickerLinka.Items[PickerLinka.SelectedIndex];

        seznamZastavekLinky = TramvajData.Linky[vybranaLinka];
        indexAktualniZastavky = PickerStartZastavka.SelectedIndex;

        aktualniJizda = new Jizda { Id = Guid.NewGuid(), Datum = DateTime.Now, Linka = vybranaLinka, Vuz = nazevVozu, PocitadloOsob = 0 };

        jeNaCeste = false; pocetStojicich = 0; LblPocetStojicich.Text = "0";
        _prenasenyPasazer = null; jeRezimPresazovani = false; ZrusitVyberZdroje();

        if (await NačístAVykreslitVuz(nazevVozu))
        {
            AktualizovatInfoPanel();
            GridJizda.IsVisible = true; StartPanel.IsVisible = false;
            await UlozitTempJizdu();
        }
    }

    private async void OnKonecClicked(object sender, EventArgs e) { await UkoncitJizdu(); }

    private async Task UkoncitJizdu()
    {
        if (!await DisplayAlert("Konec jízdy", "Ukončit a uložit do historie?", "Ano", "Ne")) return;

        UlozitZaznam(seznamZastavekLinky[indexAktualniZastavky] + " (Výstup)");
        string path = Path.Combine(FileSystem.AppDataDirectory, "historie_jizd.json");
        await File.AppendAllTextAsync(path, JsonSerializer.Serialize(aktualniJizda) + Environment.NewLine);

        if (File.Exists(TempFilePath)) File.Delete(TempFilePath);
        EntryPoznamka.Text = ""; GridJizda.IsVisible = false; StartPanel.IsVisible = true;
        await DisplayAlert("Hotovo", "Jízda uložena.", "OK");
    }

    private void AktualizovatInfoPanel()
    {
        LblLinkaInfo.Text = $"{aktualniJizda.Linka} ({aktualniJizda.Vuz})";

        if (indexAktualniZastavky < seznamZastavekLinky.Count)
        {
            string aktualniZastavka = seznamZastavekLinky[indexAktualniZastavky];
            string pristiZastavka = (indexAktualniZastavky + 1 < seznamZastavekLinky.Count) ? seznamZastavekLinky[indexAktualniZastavky + 1] : "Konečná";

            if (!jeNaCeste)
            {
                // STOJÍME NA ZASTÁVCE
                LblAktualniStav.Text = $"Stanice: {aktualniZastavka}";
                LblAktualniStav.TextColor = App.Current.RequestedTheme == AppTheme.Dark ? Colors.White : Colors.Black;

                if (indexAktualniZastavky < seznamZastavekLinky.Count - 1)
                {
                    LblPristiZastavka.Text = $"Směr: {pristiZastavka}";
                    BtnAkce.Text = "ODJEZD ❯";
                    BtnAkce.BackgroundColor = Colors.Black;
                }
                else
                {
                    LblPristiZastavka.Text = "Konec trasy";
                    BtnAkce.Text = "UKONČIT";
                    BtnAkce.BackgroundColor = Colors.DarkRed;
                }
            }
            else
            {
                // JSME NA CESTĚ
                LblAktualniStav.Text = "Na cestě...";
                LblAktualniStav.TextColor = Color.FromArgb("#2196F3");

                LblPristiZastavka.Text = $"Příští: {aktualniZastavka}";
                BtnAkce.Text = "PŘÍJEZD ❯";
                BtnAkce.BackgroundColor = Color.FromArgb("#2196F3");
            }
        }
        AktualizovatCelkovyPocetStojicich();
    }

    // ========================================================================================
    // 4. OBSLUŽNÉ METODY UI (Spodní panel)
    // ========================================================================================

    private void OnPresaditClicked(object sender, EventArgs e)
    {
        jeRezimPresazovani = !jeRezimPresazovani;
        ZrusitVyberZdroje();

        if (jeRezimPresazovani)
        {
            BtnPresadit.BackgroundColor = Colors.Orange;
            BtnPresadit.TextColor = Colors.Black;
            BtnPresadit.Text = "VYBER OSOBU";
        }
        else
        {
            BtnPresadit.BackgroundColor = Color.FromArgb("#333");
            BtnPresadit.TextColor = Colors.White;
            BtnPresadit.Text = "PŘESADIT";
        }
    }

    private async void OnStojiciPlus(object sender, EventArgs e)
    {
        pocetStojicich++;
        AktualizovatCelkovyPocetStojicich();
        await UlozitTempJizdu();
    }

    private async void OnStojiciMinus(object sender, EventArgs e)
    {
        if (pocetStojicich > 0) pocetStojicich--;
        AktualizovatCelkovyPocetStojicich();
        await UlozitTempJizdu();
    }

    private void OnModeAgeClicked(object sender, EventArgs e)
    {
        if (sender == BtnModeDite) aktualniRezimVeku = VekovaSkupina.Dite;
        else if (sender == BtnModeSenior) aktualniRezimVeku = VekovaSkupina.Senior;
        else if (sender == BtnModeAdolescent) aktualniRezimVeku = VekovaSkupina.Adolescent;
        else aktualniRezimVeku = VekovaSkupina.Dospely;
        UpdateAgeButtonsUI();
    }

    private void UpdateAgeButtonsUI()
    {
        var btnList = new[] { BtnModeDite, BtnModeDospely, BtnModeSenior, BtnModeAdolescent };
        foreach (var b in btnList) { b.BackgroundColor = Colors.LightGray; b.TextColor = Colors.Black; }

        switch (aktualniRezimVeku)
        {
            case VekovaSkupina.Dite: BtnModeDite.BackgroundColor = Colors.LimeGreen; BtnModeDite.TextColor = Colors.White; break;
            case VekovaSkupina.Senior: BtnModeSenior.BackgroundColor = Colors.Orange; BtnModeSenior.TextColor = Colors.White; break;
            case VekovaSkupina.Adolescent: BtnModeAdolescent.BackgroundColor = Colors.Purple; BtnModeAdolescent.TextColor = Colors.White; break;
            default: BtnModeDospely.BackgroundColor = Colors.Black; BtnModeDospely.TextColor = Colors.White; break;
        }
    }

    private async void OnZpetClicked(object sender, EventArgs e)
    {
        if (aktualniJizda.Zastavky.Count == 0) { await DisplayAlert("Info", "Jsi na startu jízdy.", "OK"); return; }

        // 1. Získáme poslední uložený záznam (abychom obnovili stav lidí)
        var z = aktualniJizda.Zastavky.Last();
        ObnovitGrafikuSedadel(z.ObsazenaSedadla);
        EntryPoznamka.Text = z.Poznamka;

        // Obnovení počítadel
        int celkem = z.PocetStojicich;
        int vZonach = z.ObsazenaSedadla.Sum(s => s.StojiciPasazeri != null ? s.StojiciPasazeri.Count : 0);
        pocetStojicich = Math.Max(0, celkem - vZonach);
        LblPocetStojicich.Text = celkem.ToString();

        // 2. Odstraníme tento poslední záznam z historie
        aktualniJizda.Zastavky.RemoveAt(aktualniJizda.Zastavky.Count - 1);

        // 3. ZJISTÍME NOVÝ STAV podle toho, co TEĎ zbylo jako poslední
        var novyPosledni = aktualniJizda.Zastavky.LastOrDefault();

        if (novyPosledni == null)
        {
            // Jsme úplně na začátku -> vrátíme vše do stavu před prvním odjezdem
            // Index se musí vrátit na startovní zastávku, která byla vybrána v pickeru.
            // Protože se index v OnAkceClicked posouvá až PO uložení jízdy, musíme ho vrátit.
            jeNaCeste = false;
        }
        else
        {
            // Podle typu posledního záznamu určíme, kde jsme
            if (novyPosledni.NazevZastavky.Contains("➝"))
            {
                // Poslední záznam je JÍZDA (A->B). Čekáme na PŘÍJEZD do B.
                jeNaCeste = false;
            }
            else
            {
                // Poslední záznam je STANICE (A). Čekáme na ODJEZD z A.
                jeNaCeste = true;
            }
        }

        // KOREKCE INDEXU:
        // Pokud jsme smazali záznam "Jízda X->Y", vrátili jsme se na stanici X.
        // Index musíme snížit, protože posun na Y byl smazán.
        if (z.NazevZastavky.Contains("➝"))
        {
            if (indexAktualniZastavky > 0) indexAktualniZastavky--;
            jeNaCeste = true; // Jsme zpět na stanici
        }
        else
        {
            // Pokud jsme smazali "Stanice X", vrátili jsme se do stavu "Na cestě do X".
            // Index neměníme, protože cílová stanice je stále X.
            jeNaCeste = false;
        }

        // Speciální případ: Smazali jsme úplně první záznam
        if (aktualniJizda.Zastavky.Count == 0)
        {
            jeNaCeste = false;
            // Index zůstává tam, kde je (startovní pozice)
        }

        AktualizovatInfoPanel();
        await UlozitTempJizdu();
    }

    // ========================================================================================
    // 5. NAČÍTÁNÍ A VYKRESLOVÁNÍ
    // ========================================================================================

    private async Task<bool> NačístAVykreslitVuz(string nazevVozu)
    {
        string soubor = $"tram_{nazevVozu.Replace(" ", "_")}.json";
        string cesta = Path.Combine(FileSystem.AppDataDirectory, soubor);
        if (!File.Exists(cesta)) { await DisplayAlert("Chyba", "Soubor vozu chybí.", "OK"); return false; }

        var config = JsonSerializer.Deserialize<TramvajConfig>(await File.ReadAllTextAsync(cesta));
        if (config == null) return false;

        int[,] mapa = new int[config.PocetRad, config.PocetSloupcu];
        var mapaOrientace = new Dictionary<string, int>();
        int idx = 0;
        var listDveri = new Dictionary<string, string>();
        char oznaceniDveri = 'α';

        for (int r = 0; r < config.PocetRad; r++)
            for (int s = 0; s < config.PocetSloupcu; s++)
            {
                if (idx < config.MapaData.Count)
                {
                    int kod = config.MapaData[idx++];
                    mapa[r, s] = kod;
                    if (kod == 9)
                    {
                        string n = null;
                        if (listDveri.ContainsKey($"{r},{s - 1}")) n = listDveri[$"{r},{s - 1}"];
                        else if (listDveri.ContainsKey($"{r - 1},{s}")) n = listDveri[$"{r - 1},{s}"];
                        if (n == null) { n = oznaceniDveri.ToString(); oznaceniDveri++; }
                        listDveri[$"{r},{s}"] = n;
                    }
                    if (kod >= 1 && kod <= 4) mapaOrientace[$"{r},{s}"] = kod;
                }
            }
        vybraneDvere = listDveri.Count > 0 ? "α" : "?";
        VykresliTramvaj(mapa, mapaOrientace, listDveri);
        return true;
    }

    private void VykresliTramvaj(int[,] mapa, Dictionary<string, int> orientace, Dictionary<string, string> nazvyDveri)
    {
        TramvajGrid.Children.Clear(); TramvajGrid.RowDefinitions.Clear(); TramvajGrid.ColumnDefinitions.Clear();
        vazbaTlacitek.Clear(); tlacitkaDveri.Clear();

        bool isTablet = DeviceInfo.Idiom == DeviceIdiom.Tablet;
        double btnSize = isTablet ? 85 : 50;

        // Zjištění aktuálního tématu pro barvu textu
        bool isDark = App.Current.RequestedTheme == AppTheme.Dark;
        Color textColorDimmed = isDark ? Colors.LightGray : Colors.Gray;

        int rows = mapa.GetLength(0), cols = mapa.GetLength(1);
        for (int i = 0; i < rows; i++) TramvajGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        for (int i = 0; i < cols; i++) TramvajGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Star });

        char oznaceniZony = 'A';

        for (int r = 0; r < rows; r++)
        {
            for (int s = 0; s < cols; s++)
            {
                int kod = mapa[r, s];
                View prvek;

                if (kod == 0 || kod == 5) // Zóny
                {
                    string nazevZony = kod == 5 ? "S" : GenerujNazevZony(ref oznaceniZony);
                    var sedadloData = new Sedadlo { Radek = r, Sloupec = s, Orientace = 0, Nazev = nazevZony };
                    var btn = new Button
                    {
                        Text = nazevZony,
                        BackgroundColor = Colors.Transparent,
                        HeightRequest = btnSize,
                        WidthRequest = btnSize,
                        Margin = 2,
                        Padding = 0,
                        BorderColor = textColorDimmed, // Dynamická barva
                        BorderWidth = 1,
                        CornerRadius = 5,
                        TextColor = textColorDimmed,   // Dynamická barva
                        FontSize = isTablet ? 16 : 10,
                        FontAttributes = FontAttributes.None
                    };
                    btn.Clicked += OnSedadloClicked;
                    vazbaTlacitek.Add(btn, sedadloData);
                    prvek = btn;
                }
                else if (kod == 9) // Dveře
                {
                    string nazev = nazvyDveri.ContainsKey($"{r},{s}") ? nazvyDveri[$"{r},{s}"] : "?";
                    var btn = new Button
                    {
                        BackgroundColor = Colors.LightGreen,
                        HeightRequest = btnSize,
                        WidthRequest = isTablet ? 25 : 15,
                        Text = nazev,
                        FontSize = isTablet ? 16 : 10,
                        TextColor = Colors.DarkGreen // Vždy tmavá
                    };
                    btn.BindingContext = nazev; btn.Clicked += OnDvereMapClicked;
                    tlacitkaDveri.Add($"{r},{s}", btn);
                    prvek = btn;
                }
                else if (kod >= 1 && kod <= 4) // Sedadlo
                {
                    var sedadloData = new Sedadlo { Radek = r, Sloupec = s, Orientace = orientace.ContainsKey($"{r},{s}") ? orientace[$"{r},{s}"] : 0 };
                    var btn = new Button
                    {
                        BackgroundColor = sedadloData.Barva,
                        HeightRequest = btnSize,
                        WidthRequest = btnSize,
                        Margin = 2,
                        CornerRadius = 10,
                        BorderColor = Colors.Black,
                        BorderWidth = 1,
                        TextColor = Colors.White,
                        FontSize = isTablet ? 20 : 14,
                        FontAttributes = FontAttributes.Bold
                    };
                    ObnovitIkonuSedadla(btn, sedadloData);
                    btn.Clicked += OnSedadloClicked;
                    vazbaTlacitek.Add(btn, sedadloData);
                    prvek = btn;
                }
                else // Kloub, Schody
                {
                    var box = new BoxView { HeightRequest = (kod == 7 || kod == 8) ? (btnSize * 0.6) : btnSize, WidthRequest = btnSize, Margin = new Thickness(0, 5, 0, 5), CornerRadius = 5 };
                    if (kod == 7) box.Color = Colors.DarkSlateGray; else box.Color = Colors.IndianRed;
                    prvek = box;
                }
                TramvajGrid.Add(prvek, s, r);
            }
        }
        AktualizovatGrafikuDveri();
    }

    private string GenerujNazevZony(ref char pismeno)
    {
        string n = pismeno.ToString();
        pismeno++;
        if (pismeno > 'Z') pismeno = 'A';
        return n;
    }

    private void ObnovitGrafikuSedadel(List<Sedadlo> ulozenaSedadla)
    {
        bool isTablet = DeviceInfo.Idiom == DeviceIdiom.Tablet;
        double fontSizeNormal = isTablet ? 16 : 10;

        foreach (var kvp in vazbaTlacitek)
        {
            Button btn = kvp.Key;
            Sedadlo dataTlacitka = kvp.Value;
            var ulozene = ulozenaSedadla.FirstOrDefault(s => s.Radek == dataTlacitka.Radek && s.Sloupec == dataTlacitka.Sloupec);

            if (ulozene != null)
            {
                dataTlacitka.Stav = ulozene.Stav;
                dataTlacitka.Vek = ulozene.Vek;
                dataTlacitka.IdOsoby = ulozene.IdOsoby;
                dataTlacitka.VstupniDvere = ulozene.VstupniDvere;
                dataTlacitka.StojiciPasazeri = ulozene.StojiciPasazeri ?? new List<Pasazer>();
                dataTlacitka.PocetStojicichZde = ulozene.PocetStojicichZde;
                dataTlacitka.Nazev = ulozene.Nazev;

                btn.Text = dataTlacitka.PopisekUI;

                if (dataTlacitka.Orientace == 0 && dataTlacitka.StojiciPasazeri.Count > 0)
                    AktualizujVzhledZony(btn, dataTlacitka);
                else if (dataTlacitka.Orientace != 0)
                {
                    btn.BackgroundColor = dataTlacitka.Barva;
                    btn.BorderColor = dataTlacitka.BarvaRamce;
                    btn.BorderWidth = dataTlacitka.SirkaRamce;
                }
            }
            else
            {
                dataTlacitka.Stav = StavSedadla.Prazdne;
                dataTlacitka.Vek = VekovaSkupina.Dospely;
                dataTlacitka.IdOsoby = null;
                dataTlacitka.VstupniDvere = "?";
                dataTlacitka.PocetStojicichZde = 0;
                dataTlacitka.StojiciPasazeri.Clear();

                ObnovitIkonuSedadla(btn, dataTlacitka);
                if (dataTlacitka.Orientace == 0) AktualizujVzhledZony(btn, dataTlacitka);
                else
                {
                    btn.BackgroundColor = dataTlacitka.Barva;
                    btn.BorderColor = dataTlacitka.BarvaRamce;
                    btn.BorderWidth = dataTlacitka.SirkaRamce;
                }
            }
        }
        AktualizovatCelkovyPocetStojicich();
    }

    private void OnDvereMapClicked(object sender, EventArgs e)
    {
        if (sender is Button b)
        {
            string n = (string)b.BindingContext;
            vybraneDvere = (vybraneDvere == n) ? "?" : n;
            AktualizovatGrafikuDveri();
        }
    }

    private void AktualizovatGrafikuDveri()
    {
        foreach (var k in tlacitkaDveri)
        {
            string n = (string)k.Value.BindingContext;
            if (n == vybraneDvere && n != "?")
            {
                k.Value.BackgroundColor = Colors.Orange;
                k.Value.Scale = 1.1;
            }
            else
            {
                k.Value.BackgroundColor = Colors.LightGreen;
                k.Value.Scale = 1.0;
            }
        }
    }

    private async void ZkusitObnovitJizdu()
    {
        if (File.Exists(TempFilePath))
        {
            if (await DisplayAlert("Obnovení", "Obnovit jízdu z minula?", "Ano", "Ne"))
            {
                try
                {
                    var json = await File.ReadAllTextAsync(TempFilePath);
                    var nactena = JsonSerializer.Deserialize<Jizda>(json);
                    if (nactena != null)
                    {
                        aktualniJizda = nactena;
                        seznamZastavekLinky = TramvajData.Linky[aktualniJizda.Linka];

                        var last = aktualniJizda.Zastavky.LastOrDefault();
                        if (last != null)
                        {
                            ObnovitGrafikuSedadel(last.ObsazenaSedadla);
                            indexAktualniZastavky = aktualniJizda.Zastavky.Count(z => !z.NazevZastavky.Contains("➝"));
                            if (!last.NazevZastavky.Contains("➝")) indexAktualniZastavky--;
                            jeNaCeste = last.NazevZastavky.Contains("➝");
                        }

                        await NačístAVykreslitVuz(aktualniJizda.Vuz);
                        AktualizovatInfoPanel();
                        GridJizda.IsVisible = true;
                        StartPanel.IsVisible = false;
                        return;
                    }
                }
                catch { }
            }
            try { File.Delete(TempFilePath); } catch { }
        }
    }

    private async Task UlozitTempJizdu()
    {
        try { await File.WriteAllTextAsync(TempFilePath, JsonSerializer.Serialize(aktualniJizda)); } catch { }
    }

    private void NacistSeznamVozu()
    {
        if (!Directory.Exists(FileSystem.AppDataDirectory)) return;
        PickerVuzStart.Items.Clear();
        foreach (var f in Directory.GetFiles(FileSystem.AppDataDirectory, "tram_*.json"))
            PickerVuzStart.Items.Add(Path.GetFileName(f).Replace("tram_", "").Replace(".json", "").Replace("_", " "));
    }

    private void NaplnitPickerLinek()
    {
        PickerLinka.Items.Clear();
        foreach (var k in TramvajData.Linky.Keys) PickerLinka.Items.Add(k);
    }

    private void OnLinkaSelected(object sender, EventArgs e)
    {
        if (PickerLinka.SelectedIndex != -1)
        {
            PickerStartZastavka.Items.Clear();
            foreach (var i in TramvajData.Linky[PickerLinka.Items[PickerLinka.SelectedIndex]])
                PickerStartZastavka.Items.Add(i);
            PickerStartZastavka.SelectedIndex = 0;
        }
    }
}