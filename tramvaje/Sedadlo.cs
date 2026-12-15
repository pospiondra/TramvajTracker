using System.Text.Json.Serialization;

namespace TramvajTracker
{
    // Stavy, které budeme cyklovat
    public enum StavSedadla
    {
        Prazdne,
        Muz,
        Zena,
        Par
    }

    public class Sedadlo
    {
        public int Radek { get; set; }
        public int Sloupec { get; set; }
        public StavSedadla Stav { get; set; } = StavSedadla.Prazdne;

        // Vlastnost, která nám vrátí barvu podle stavu
        [JsonIgnore] // Tuto vlastnost neukládáme do souboru, je jen pro grafiku
        public Color Barva
        {
            get
            {
                return Stav switch
                {
                    StavSedadla.Prazdne => Colors.LightGray,
                    StavSedadla.Muz => Colors.CornflowerBlue, // Modrá
                    StavSedadla.Zena => Colors.PaleVioletRed, // Červená/Růžová
                    StavSedadla.Par => Colors.SeaGreen,       // Zelená
                    _ => Colors.LightGray
                };
            }
        }
    }

    // Pomocná třída pro uložení celého záznamu jedné zastávky
    public class ZaznamZastavky
    {
        public DateTime Cas { get; set; }
        public string Zastavka { get; set; } // Zatim jen cislo poradi
        public List<Sedadlo> ObsazenaSedadla { get; set; }
    }
}