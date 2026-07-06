namespace TeatruApp.Models
{
    public class SpectacolProgramViewModel
    {
        public int IdProgram { get; set; }
        public int IdSpectacol { get; set; }
        public string Titlu { get; set; }
        public DateTime Data { get; set; }
        public TimeSpan Ora { get; set; }
        public string Locatie { get; set; }
        public decimal Pret { get; set; }
    }

}
