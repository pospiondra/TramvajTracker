using System.Text.Json.Serialization;
using Colors = Microsoft.Maui.Graphics.Colors;

namespace TramvajTracker
{
    // 1. PŘIDÁNA POLOŽKA ZenaKocarek
    public enum StavSedadla { Prazdne, Muz, Zena, Ja, ZenaKocarek }
    public enum VekovaSkupina { Dospely, Dite, Senior, Adolescent }

    public class Pasazer
    {
        public int? IdOsoby { get; set; }
        public StavSedadla Pohlavi { get; set; }
        public VekovaSkupina Vek { get; set; }
    }

    public class Sedadlo
    {
        public int Radek { get; set; }
        public int Sloupec { get; set; }

        public StavSedadla Stav { get; set; } = StavSedadla.Prazdne;
        public VekovaSkupina Vek { get; set; } = VekovaSkupina.Dospely;

        public int? IdOsoby { get; set; }
        public string VstupniDvere { get; set; } = "?";
        public int Orientace { get; set; } = 0;

        public int PocetStojicichZde { get; set; } = 0;
        public List<Pasazer> StojiciPasazeri { get; set; } = new List<Pasazer>();
        public string Nazev { get; set; } = "";

        [JsonIgnore]
        public Color Barva => Stav switch
        {
            StavSedadla.Prazdne => Colors.LightGray,
            StavSedadla.Muz => Colors.CornflowerBlue,
            StavSedadla.Zena => Colors.PaleVioletRed,
            StavSedadla.Ja => Colors.Red,
            StavSedadla.ZenaKocarek => Colors.Magenta, // 2. BARVA PRO KOČÁREK
            _ => Colors.LightGray
        };

        [JsonIgnore]
        public Color BarvaRamce => Vek switch
        {
            VekovaSkupina.Senior => Colors.Orange,
            VekovaSkupina.Dite => Colors.LimeGreen,
            VekovaSkupina.Adolescent => Colors.Purple,
            _ => Colors.Black
        };

        [JsonIgnore]
        public double SirkaRamce => Vek == VekovaSkupina.Dospely ? 1 : 4;

        [JsonIgnore]
        public string PopisekUI
        {
            get
            {
                if (StojiciPasazeri.Count > 0) return $"{Nazev}\n({StojiciPasazeri.Count})";
                if (PocetStojicichZde > 0) return PocetStojicichZde.ToString();

                if (!string.IsNullOrEmpty(Nazev) && Orientace == 0 && Stav == StavSedadla.Prazdne) return Nazev;

                if (Stav == StavSedadla.Prazdne) return "";

                if (Stav == StavSedadla.Ja) return "JÁ";

                // 3. POPISEK PRO KOČÁREK (pokud by seděl na sedadle, což je nepravděpodobné, ale pro jistotu)
                if (Stav == StavSedadla.ZenaKocarek) return $"K{IdOsoby}";

                string p = Stav == StavSedadla.Zena ? "Ž" : "M";
                return $"{p}{IdOsoby}";
            }
        }
    }

    public class ZaznamZastavky
    {
        public DateTime Cas { get; set; }
        public string NazevZastavky { get; set; } = "";
        public string Poznamka { get; set; } = "";
        public int PocetStojicich { get; set; } = 0;
        public List<Sedadlo> ObsazenaSedadla { get; set; } = new List<Sedadlo>();
    }

    public class Jizda
    {
        public Guid Id { get; set; } = Guid.NewGuid();
        public string Linka { get; set; } = "";
        public string Vuz { get; set; } = "";
        public DateTime Datum { get; set; } = DateTime.Now;
        public List<ZaznamZastavky> Zastavky { get; set; } = new List<ZaznamZastavky>();
        public int PocitadloOsob { get; set; } = 0;
    }
}