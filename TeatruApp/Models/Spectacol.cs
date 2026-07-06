using System;

namespace TeatruApp.Models
{
    public class Spectacol
    {
        public int Id { get; set; } // Corespunde lui id_spectacol
        public string Titlu { get; set; }
        public int DurataMin { get; set; } 
        public DateTime Data { get; set; }
        public string Locatie { get; set; }
        public decimal Pret { get; set; }
        public string Descriere { get; set; }
        public string? ImaginePath { get; set; }
    }
}