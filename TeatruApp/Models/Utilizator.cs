namespace TeatruApp.Models
{
    public class Utilizator
    {
        public int Id { get; set; }
        public string Username { get; set; } = string.Empty;
        public string Parola { get; set; } = string.Empty;
        public string Nume { get; set; } = string.Empty;
        public string Prenume { get; set; } = string.Empty;
        public DateTime DataNasterii { get; set; }
        public string Email { get; set; } = string.Empty;
        public string Telefon { get; set; } = string.Empty;
        public string TipUtilizator { get; set; } = "client";
    }
}