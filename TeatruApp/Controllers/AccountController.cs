using Microsoft.AspNetCore.Mvc;
using TeatruApp.Data;
using TeatruApp.Models;
using Microsoft.Data.SqlClient;

namespace TeatruApp.Controllers
{
    public class AccountController : Controller
    {
        private readonly DatabaseHelper _db;

        public AccountController(IConfiguration configuration)
        {
            _db = new DatabaseHelper(configuration.GetConnectionString("TeatruDev"));
        }

        [HttpGet]
        public IActionResult Login() => View();

        [HttpPost]
        public IActionResult Login(string username, string parola)
        {
            Utilizator? utilizator = null;

            using (SqlConnection connection = _db.GetConnection())
            {
                connection.Open();
                string query = "SELECT id_utilizator, username, parola, tip_utilizator FROM UTILIZATOR WHERE username = @username AND parola = @parola";

                using (SqlCommand cmd = new SqlCommand(query, connection))
                {
                    cmd.Parameters.AddWithValue("@username", username);
                    cmd.Parameters.AddWithValue("@parola", parola);

                    using (SqlDataReader reader = cmd.ExecuteReader())
                    {
                        if (reader.Read())
                        {
                            utilizator = new Utilizator
                            {
                                Id = (int)reader["id_utilizator"],
                                Username = reader["username"].ToString() ?? "",
                                Parola = reader["parola"].ToString() ?? "",
                                TipUtilizator = reader["tip_utilizator"].ToString() ?? ""
                            };
                        }
                    }
                }
            }

            if (utilizator != null)
            {
                HttpContext.Session.SetString("Username", utilizator.Username);
                HttpContext.Session.SetString("TipUtilizator", utilizator.TipUtilizator);

                // Opțional: redirecționăm direct la Index în loc de pagina de succes
                return RedirectToAction("Index", "Home");
            }

            ViewBag.Eroare = "Username sau parolă incorecte.";
            return View();
        }

        public IActionResult Logout()
        {
            HttpContext.Session.Clear();
            return RedirectToAction("Index", "Home");
        }

        // Adaugă aceste metode în AccountController.cs

        // =========================================
        // 1. REZERVĂRILE MELE
        // =========================================
        // Înlocuiește metoda existentă în AccountController.cs
        // În AccountController.cs
        public IActionResult RezervarileMele()
        {
            var username = HttpContext.Session.GetString("Username");
            if (string.IsNullOrEmpty(username)) return RedirectToAction("Login");

            List<dynamic> rezervari = new List<dynamic>();

            using (SqlConnection conn = _db.GetConnection())
            {
                conn.Open();
                // Folosim LEFT JOIN pe CARD_BANCAR pentru ca biletul să apară chiar dacă cardul a fost șters
                string query = @"
            SELECT 
                r.id_program, 
                r.id_loc, 
                s.titlu, 
                p.data, 
                p.ora, 
                sa.nume_sala, 
                l.nume_loc,
                p.pret,
                c.numar_card
            FROM REZERVARE r
            INNER JOIN UTILIZATOR u ON r.id_utilizator = u.id_utilizator
            INNER JOIN PROGRAM p ON r.id_program = p.id_program
            INNER JOIN SPECTACOL s ON p.id_spectacol = s.id_spectacol
            INNER JOIN SALA sa ON p.id_sala = sa.id_sala
            INNER JOIN LOC l ON r.id_loc = l.id_loc
            LEFT JOIN CARD_BANCAR c ON r.id_card = c.id_card
            WHERE u.username = @u
            ORDER BY p.data DESC, p.ora DESC";

                using (SqlCommand cmd = new SqlCommand(query, conn))
                {
                    cmd.Parameters.AddWithValue("@u", username);
                    using (SqlDataReader reader = cmd.ExecuteReader())
                    {
                        while (reader.Read())
                        {
                            rezervari.Add(new
                            {
                                IdProgram = (int)reader["id_program"],
                                IdLoc = (int)reader["id_loc"],
                                Titlu = reader["titlu"]?.ToString(),
                                // Convertim data pentru afișare frumoasă în View
                                Data = ((DateTime)reader["data"]).ToString("dd/MM/yyyy"),
                                Ora = reader["ora"].ToString(),
                                Sala = reader["nume_sala"]?.ToString(),
                                Loc = reader["nume_loc"]?.ToString(),
                                Pret = (decimal)reader["pret"],
                                CardInfo = reader["numar_card"] != DBNull.Value
                                           ? "**** " + reader["numar_card"].ToString().Substring(Math.Max(0, reader["numar_card"].ToString().Length - 4))
                                           : "Card șters"
                            });
                        }
                    }
                }
            }
            return View(rezervari);
        }
        [HttpGet]
        public IActionResult Profil()
        {
            var username = HttpContext.Session.GetString("Username");
            if (string.IsNullOrEmpty(username)) return RedirectToAction("Login");

            Utilizator? u = null;
            using (SqlConnection conn = _db.GetConnection())
            {
                conn.Open();
                // Extragem toate coloanele necesare din baza de date
                string query = "SELECT id_utilizator, username, parola, nume, prenume, email, telefon, data_nasterii FROM UTILIZATOR WHERE username=@u";
                using (SqlCommand cmd = new SqlCommand(query, conn))
                {
                    cmd.Parameters.AddWithValue("@u", username);
                    using (SqlDataReader r = cmd.ExecuteReader())
                    {
                        if (r.Read())
                        {
                            u = new Utilizator
                            {
                                Id = (int)r["id_utilizator"],
                                Username = r["username"].ToString() ?? "",
                                Parola = r["parola"].ToString() ?? "",
                                Nume = r["nume"].ToString() ?? "",
                                Prenume = r["prenume"].ToString() ?? "",
                                Email = r["email"].ToString() ?? "",
                                Telefon = r["telefon"].ToString() ?? "",
                                DataNasterii = r["data_nasterii"] != DBNull.Value ? (DateTime)r["data_nasterii"] : DateTime.Now
                            };
                        }
                    }
                }
            }
            return View(u); // Modelul trimis aici va completa automat căsuțele în View
        }

        // =========================================
        // 2. MODIFICARE PROFIL (POST) - Salvează datele
        // =========================================
        [HttpPost]
        public IActionResult Profil(Utilizator uModificat)
        {
            using (SqlConnection conn = _db.GetConnection())
            {
                conn.Open();
                // Actualizăm toate câmpurile în baza de date
                string query = @"UPDATE UTILIZATOR 
                         SET username=@u, parola=@p, nume=@n, prenume=@pr, email=@e, telefon=@t, data_nasterii=@d 
                         WHERE id_utilizator=@id";
                using (SqlCommand cmd = new SqlCommand(query, conn))
                {
                    cmd.Parameters.AddWithValue("@u", uModificat.Username);
                    cmd.Parameters.AddWithValue("@p", uModificat.Parola);
                    cmd.Parameters.AddWithValue("@n", uModificat.Nume);
                    cmd.Parameters.AddWithValue("@pr", uModificat.Prenume);
                    cmd.Parameters.AddWithValue("@e", uModificat.Email);
                    cmd.Parameters.AddWithValue("@t", uModificat.Telefon);
                    cmd.Parameters.AddWithValue("@d", uModificat.DataNasterii);
                    cmd.Parameters.AddWithValue("@id", uModificat.Id);
                    cmd.ExecuteNonQuery();
                }
            }

            // Actualizăm sesiunea în cazul în care username-ul a fost schimbat
            HttpContext.Session.SetString("Username", uModificat.Username);
            ViewBag.Mesaj = "Profilul a fost actualizat cu succes!";
            return View(uModificat);
        }

        [HttpPost]
        public IActionResult AdaugaCard(string numarCard, string cvv, string expirare)
        {
            var username = HttpContext.Session.GetString("Username");
            if (string.IsNullOrEmpty(username)) return RedirectToAction("Login", "Account");

            using var conn = _db.GetConnection();
            conn.Open();

            // Luăm id-ul utilizatorului logat
            string queryId = "SELECT id_utilizator FROM UTILIZATOR WHERE username = @u";
            int idU = (int)new SqlCommand(queryId, conn).ExecuteScalar();

            // Insert card nou
            string sql = "INSERT INTO CARD_BANCAR (id_utilizator, numar_card, cvv, data_expirare) VALUES (@id, @n, @c, @e)";
            using var cmd = new SqlCommand(sql, conn);
            cmd.Parameters.AddWithValue("@id", idU);
            cmd.Parameters.AddWithValue("@n", numarCard);
            cmd.Parameters.AddWithValue("@c", cvv);
            cmd.Parameters.AddWithValue("@e", expirare);

            cmd.ExecuteNonQuery();
            return RedirectToAction("Profil", "Account");
        }
    }
}