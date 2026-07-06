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
            _db = new DatabaseHelper(configuration.GetConnectionString("TeatruDev"));
        }
        public string Test()
        {
            return "Controllerul functioneaza!";
        }
        [Route("Card/ListaCarduri")] // Aceasta asigură că adresa URL este corectă
        public IActionResult ListaCarduri()
        {
            var user = HttpContext.Session.GetString("Username");
            if (string.IsNullOrEmpty(user)) return RedirectToAction("Login", "Account");

            var carduri = new List<dynamic>();
            using (var conn = _db.GetConnection())
            {
                conn.Open();
                string query = @"SELECT c.* FROM CARD_BANCAR c 
                         JOIN UTILIZATOR u ON c.id_utilizator = u.id_utilizator 
                         WHERE u.username = @u 
                         ORDER BY c.este_implicit DESC";

                using var cmd = new SqlCommand(query, conn);
                cmd.Parameters.AddWithValue("@u", user);
                using var r = cmd.ExecuteReader();
                while (r.Read())
                {
                    carduri.Add(new
                    {
                        IdCard = r["id_card"],
                        Numar = r["numar_card"].ToString(),
                        Titular = r["nume_titular"] != DBNull.Value ? r["nume_titular"].ToString() : "Fără nume",
                        Exp = r["data_expirare"].ToString(),
                        Sold = r["sold"] != DBNull.Value ? (decimal)r["sold"] : 0m,
                        Implicit = r["este_implicit"] != DBNull.Value && Convert.ToBoolean(r["este_implicit"])
                    });
                }
            }

            // MODIFICARE AICI: Îi dăm calea exactă către folderul Shared
            return View("~/Views/Shared/ListaCarduri.cshtml", carduri);
        }

        [HttpPost]
        public IActionResult SeteazaImplicit(int id_card)
        {
            var user = HttpContext.Session.GetString("Username");
            using var conn = _db.GetConnection();
            conn.Open();
            // Resetăm restul cardurilor
            new SqlCommand($"UPDATE CARD_BANCAR SET este_implicit = 0 WHERE id_utilizator = (SELECT id_utilizator FROM UTILIZATOR WHERE username = '{user}')", conn).ExecuteNonQuery();
            // Setăm cardul nou ca implicit
            new SqlCommand($"UPDATE CARD_BANCAR SET este_implicit = 1 WHERE id_card = {id_card}", conn).ExecuteNonQuery();

            return RedirectToAction("ListaCarduri");
        }

        [HttpPost]
        public IActionResult Sterge(int id_card)
        {
            using var conn = _db.GetConnection();
            conn.Open();
            new SqlCommand($"DELETE FROM CARD_BANCAR WHERE id_card = {id_card}", conn).ExecuteNonQuery();
            return RedirectToAction("ListaCarduri");
        }
    }
}