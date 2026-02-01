namespace TramvajTracker
{
    public class TramvajConfig
    {
        public string Nazev { get; set; } = "Moje Tramvaj";
        public int PocetRad { get; set; }
        public int PocetSloupcu { get; set; }
        public List<int> MapaData { get; set; } = new List<int>();
    }
}