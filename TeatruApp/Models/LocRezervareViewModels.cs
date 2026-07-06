namespace TeatruApp.Models
{
    public class LocRezervareViewModel
    {
        public int IdLoc { get; set; }
        public string NumeLoc { get; set; } = string.Empty;
        public bool EsteRezervat { get; set; }
        public bool EsteSelectat { get; set; } = false;
    }
}
