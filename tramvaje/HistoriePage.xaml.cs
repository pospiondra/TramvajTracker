using System.Collections.ObjectModel;
using System.Text;
using System.Text.Json;

namespace TramvajTracker;

public partial class HistoriePage : ContentPage
{
    // Kolekce, která automaticky informuje UI o změnách (přidání/odebrání položky)
    private ObservableCollection<Jizda> _jizdyCollection = new ObservableCollection<Jizda>();

    public HistoriePage()
    {
        InitializeComponent();

        // Nastavíme zdroj dat pro CollectionView na naši kolekci
        CvHistorie.ItemsSource = _jizdyCollection;
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        await NacistHistorii();
    }

    private async Task NacistHistorii()
    {
        // Vyčistíme stávající data, abychom je nenačítali duplicitně při návratu na stránku
        _jizdyCollection.Clear();

        string path = Path.Combine(FileSystem.AppDataDirectory, "historie_jizd.json");
        if (File.Exists(path))
        {
            try
            {
                var lines = await File.ReadAllLinesAsync(path);
                var tempSeznam = new List<Jizda>();

                foreach (var line in lines)
                {
                    if (!string.IsNullOrWhiteSpace(line))
                    {
                        try
                        {
                            var jizda = JsonSerializer.Deserialize<Jizda>(line);
                            if (jizda != null) tempSeznam.Add(jizda);
                        }
                        catch { }
                    }
                }

                // Otočíme pořadí, aby byla nejnovější jízda nahoře
                tempSeznam.Reverse();

                // Přidáme do ObservableCollection
                foreach (var jizda in tempSeznam)
                {
                    _jizdyCollection.Add(jizda);
                }
            }
            catch { }
        }
    }

    // Tato metoda se zavolá, když v XAML swipneš a klikneš na "Smazat"
    private async void OnSmazatJizduInvoked(object sender, EventArgs e)
    {
        if (sender is SwipeItem swipeItem && swipeItem.CommandParameter is Jizda jizdaKeSmazani)
        {
            bool smazat = await DisplayAlert("Smazat záznam", $"Opravdu smazat jízdu linky {jizdaKeSmazani.Linka}?", "Ano", "Ne");

            if (!smazat) return;

            // 1. Odstraníme jízdu z UI (díky ObservableCollection zmizí ihned)
            _jizdyCollection.Remove(jizdaKeSmazani);

            // 2. Přepíšeme soubor historie, aby byla změna trvalá
            await PrepsatSouborHistorie();
        }
    }

    // Pomocná metoda: vezme aktuální seznam z obrazovky a uloží ho zpět do souboru
    private async Task PrepsatSouborHistorie()
    {
        string path = Path.Combine(FileSystem.AppDataDirectory, "historie_jizd.json");
        var sb = new StringBuilder();

        // V UI máme seznam od nejnovějšího (Reverse), ale v souboru ho chceme mít chronologicky (staré -> nové),
        // aby append fungoval správně pro budoucí jízdy. Proto seznam znovu otočíme zpět.
        // Používáme System.Linq.Enumerable.Reverse(), což vyžaduje 'using System.Linq' (implicitně v MAUI).
        foreach (var jizda in _jizdyCollection.Reverse())
        {
            string json = JsonSerializer.Serialize(jizda);
            sb.AppendLine(json);
        }

        await File.WriteAllTextAsync(path, sb.ToString());
    }

    private async void OnJizdaTapped(object sender, EventArgs e)
    {
        // Tady se nic nemění, otevírá detail
        if (sender is View view && view.BindingContext is Jizda vybranaJizda)
        {
            await view.FadeTo(0.5, 50);
            await view.FadeTo(1.0, 50);
            await Navigation.PushAsync(new DetailJizdyPage(vybranaJizda));
        }
    }
}