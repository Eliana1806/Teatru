using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using TeatruApp.Data;
using TeatruApp.Models;

namespace TeatruApp.Controllers
{
    public class CardController : Controller
    {
        private readonly DatabaseHelper _db;

        public CardController(IConfiguration configuration)
        {
            // Preluăm conexiunea definită în appsettings.json
            _db = new DatabaseHelper(configuration.GetConnectionString("TeatruDev"));
        }
        // ==========================================
        // LISTA CARDURI - Adăugat JOIN cu BANCA
        // ==========================================
        [HttpGet]
        public IActionResult ListaCarduri()
        {
            var user = HttpContext.Session.GetString("Username");
            if (string.IsNullOrEmpty(user)) return RedirectToAction("Login", "Account");

            var carduri = new List<dynamic>();

            using (var conn = _db.GetConnection())
            {
                conn.Open();
                // Avem nevoie de JOIN pentru a lua soldul real din "bancă"
                string query = @"
            SELECT c.id_card, c.numar_card, c.nume_titular, c.este_implicit, b.sold 
            FROM CARD_BANCAR c 
            JOIN BANCA b ON c.id_card_banca = b.id_card_banca
            JOIN UTILIZATOR u ON c.id_utilizator = u.id_utilizator 
            WHERE u.username = @u";

                using var cmd = new SqlCommand(query, conn);
                cmd.Parameters.AddWithValue("@u", user);

                using var r = cmd.ExecuteReader();
                while (r.Read())
                {
                    carduri.Add(new
                    {
                        IdCard = (int)r["id_card"],
                        Numar = r["numar_card"].ToString(),
                        Titular = r["nume_titular"]?.ToString() ?? "Nespecificat",
                        Implicit = Convert.ToBoolean(r["este_implicit"]),
                        Sold = (decimal)r["sold"] // Acum vine din tabelul BANCA
                    });
                }
            }
            return View(carduri);
        }

        // ==========================================
        // 2. SETARE PRINCIPAL (SeteazaImplicitJson)
        // ==========================================
        [HttpPost]
        public IActionResult SeteazaImplicitJson(int id_card)
        {
            var user = HttpContext.Session.GetString("Username");
            if (string.IsNullOrEmpty(user)) return Unauthorized();

            using var conn = _db.GetConnection();
            conn.Open();
            using var trans = conn.BeginTransaction();

            try
            {
                // Pasul A: Toate cardurile acestui user devin 0 (nu mai sunt principale)
                string sqlReset = @"UPDATE CARD_BANCAR SET este_implicit = 0 
                                    WHERE id_utilizator = (SELECT id_utilizator FROM UTILIZATOR WHERE username = @u)";
                using (var cmdReset = new SqlCommand(sqlReset, conn, trans))
                {
                    cmdReset.Parameters.AddWithValue("@u", user);
                    cmdReset.ExecuteNonQuery();
                }

                // Pasul B: Cardul selectat devine 1 (Principal)
                string sqlSet = "UPDATE CARD_BANCAR SET este_implicit = 1 WHERE id_card = @id";
                using (var cmdSet = new SqlCommand(sqlSet, conn, trans))
                {
                    cmdSet.Parameters.AddWithValue("@id", id_card);
                    cmdSet.ExecuteNonQuery();
                }

                trans.Commit();
                return Ok(); // Trimite 200 OK către JavaScript pentru a activa Glow-ul
            }
            catch
            {
                trans.Rollback();
                return BadRequest();
            }
        }

        // ==========================================
        // 3. ȘTERGERE CARD (StergeJson)
        // ==========================================
        [HttpPost]
        public IActionResult StergeJson(int id_card)
        {
            var user = HttpContext.Session.GetString("Username");
            if (string.IsNullOrEmpty(user)) return Unauthorized();

            using var conn = _db.GetConnection();
            conn.Open();

            try
            {
                // Ștergem cardul doar dacă aparține utilizatorului logat (Securitate)
                string sqlDelete = @"DELETE c FROM CARD_BANCAR c 
                                     JOIN UTILIZATOR u ON c.id_utilizator = u.id_utilizator 
                                     WHERE c.id_card = @id AND u.username = @u";

                using var cmd = new SqlCommand(sqlDelete, conn);
                cmd.Parameters.AddWithValue("@id", id_card);
                cmd.Parameters.AddWithValue("@u", user);

                int rows = cmd.ExecuteNonQuery();

                if (rows > 0) return Ok(); // Trimite 200 OK pentru a porni animația de dispariție
                else return NotFound();
            }
            catch (Exception)
            {
                // Dacă biletul este legat de tranzacții și nu ai ștergere în cascadă, va intra aici
                return BadRequest("Cardul nu poate fi șters deoarece are tranzacții asociate.");
            }
        }
    }
}