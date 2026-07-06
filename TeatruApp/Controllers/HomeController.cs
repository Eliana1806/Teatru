using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using TeatruApp.Data;
using TeatruApp.Models;

namespace TeatruApp.Controllers
{
    public class HomeController : Controller
    {
        private readonly ILogger<HomeController> _logger;
        private readonly DatabaseHelper _db;
        private readonly IWebHostEnvironment _env;

        public HomeController(
            ILogger<HomeController> logger,
            IConfiguration configuration,
            IWebHostEnvironment webHostEnvironment)
        {
            _logger = logger;
            _db = new DatabaseHelper(configuration.GetConnectionString("TeatruDev"));
            _env = webHostEnvironment;
        }

        // =============================
        // 0. Pagini Publice
        // =============================
        public IActionResult Index() => View();
        public IActionResult Privacy() => View();
        public IActionResult DespreNoi() => View();

        // =============================
        // 1. Repertoriu Spectacole
        // =============================
        public IActionResult Repertoriu()
        {
            var spectacole = new List<Spectacol>();
            using var conn = _db.GetConnection();
            conn.Open();

            string query = @"
                SELECT id_spectacol, titlu, durata_min, descriere, imagine_path 
                FROM SPECTACOL 
                ORDER BY CASE 
                    WHEN id_spectacol = 10 THEN 1
                    WHEN id_spectacol = 5  THEN 2
                    WHEN id_spectacol = 6  THEN 3
                    WHEN id_spectacol = 8  THEN 4
                    WHEN id_spectacol = 7  THEN 5
                    WHEN id_spectacol = 1  THEN 6
                    ELSE 7
                END, titlu ASC";

            using var cmd = new SqlCommand(query, conn);
            using var reader = cmd.ExecuteReader();
            while (reader.Read())
            {
                spectacole.Add(new Spectacol
                {
                    Id = (int)reader["id_spectacol"],
                    Titlu = reader["titlu"].ToString() ?? "",
                    DurataMin = (int)reader["durata_min"],
                    Descriere = reader["descriere"]?.ToString() ?? "",
                    ImaginePath = reader["imagine_path"]?.ToString() ?? "teatru_img.jpg"
                });
            }

            return View(spectacole);
        }

        // =============================
        // 2. Program & Rezervare
        // =============================
        public IActionResult Rezervare(string search, DateTime? dataSpectacol)
        {
            var username = HttpContext.Session.GetString("Username");
            if (string.IsNullOrEmpty(username))
                return RedirectToAction("Login", "Account");

            var program = new List<SpectacolProgramViewModel>();
            using var conn = _db.GetConnection();
            conn.Open();

            string query = @"
                SELECT p.id_program, s.titlu, p.data, p.ora, sa.nume_sala, p.pret
                FROM PROGRAM p
                INNER JOIN SPECTACOL s ON p.id_spectacol = s.id_spectacol
                INNER JOIN SALA sa ON p.id_sala = sa.id_sala
                WHERE 1=1";

            if (!string.IsNullOrEmpty(search)) query += " AND s.titlu LIKE @search";
            if (dataSpectacol.HasValue) query += " AND p.data = @data";

            using var cmd = new SqlCommand(query, conn);
            if (!string.IsNullOrEmpty(search)) cmd.Parameters.AddWithValue("@search", $"%{search}%");
            if (dataSpectacol.HasValue) cmd.Parameters.AddWithValue("@data", dataSpectacol.Value);

            using var reader = cmd.ExecuteReader();
            while (reader.Read())
            {
                program.Add(new SpectacolProgramViewModel
                {
                    IdProgram = (int)reader["id_program"],
                    Titlu = reader["titlu"].ToString(),
                    Data = (DateTime)reader["data"],
                    Ora = (TimeSpan)reader["ora"],
                    Locatie = reader["nume_sala"].ToString(),
                    Pret = (decimal)reader["pret"]
                });
            }

            return View(program);
        }

        // =============================
        // 3. Selecție Locuri + Refund
        // =============================
        public IActionResult RezervaLocuri(int id_program, int? id_rezervare = null)
        {
            var username = HttpContext.Session.GetString("Username");
            if (string.IsNullOrEmpty(username))
                return RedirectToAction("Login", "Account");

            ViewBag.IdProgram = id_program;
            ViewBag.IdRezervare = id_rezervare;

            var locuri = new List<LocRezervareViewModel>();
            using var conn = _db.GetConnection();
            conn.Open();

            // Refund dacă venim din modificare
            if (id_rezervare.HasValue)
            {
                using var trans = conn.BeginTransaction();
                try
                {
                    string sql = @"
                        SELECT r.id_card, p.pret, p.data, r.id_loc
                        FROM REZERVARE r
                        JOIN PROGRAM p ON r.id_program = p.id_program
                        WHERE r.id_rezervare = @id";

                    using var cmd = new SqlCommand(sql, conn, trans);
                    cmd.Parameters.AddWithValue("@id", id_rezervare.Value);

                    using var reader = cmd.ExecuteReader();
                    if (reader.Read())
                    {
                        DateTime dataSp = (DateTime)reader["data"];
                        decimal pret = (decimal)reader["pret"];
                        int idCard = (int)reader["id_card"];
                        int locVechId = (int)reader["id_loc"];

                        if (DateTime.Now.Date < dataSp.Date)
                        {
                            reader.Close();
                            new SqlCommand(@"
                                UPDATE BANCA
                                SET sold = sold + @p
                                WHERE id_card_banca = (SELECT id_card_banca FROM CARD_BANCAR WHERE id_card=@c)",
                                conn, trans)
                            { Parameters = { new("@p", pret), new("@c", idCard) } }
                            .ExecuteNonQuery();
                        }
                    }
                    reader.Close();

                    new SqlCommand("DELETE FROM REZERVARE WHERE id_rezervare = @id", conn, trans)
                    { Parameters = { new("@id", id_rezervare.Value) } }.ExecuteNonQuery();

                    trans.Commit();
                }
                catch { trans.Rollback(); }
            }

            // Preluare locuri
            string locQuery = @"
                SELECT l.id_loc, l.nume_loc, 
                       CASE WHEN r.id_rezervare IS NULL THEN 0 ELSE 1 END AS EsteRezervat
                FROM LOC l
                INNER JOIN SALA s ON l.id_sala = s.id_sala
                INNER JOIN PROGRAM p ON s.id_sala = p.id_sala
                LEFT JOIN REZERVARE r ON l.id_loc = r.id_loc AND r.id_program = @id_p
                WHERE p.id_program = @id_p
                ORDER BY l.id_loc";

            using var locCmd = new SqlCommand(locQuery, conn);
            locCmd.Parameters.AddWithValue("@id_p", id_program);
            using var readerLoc = locCmd.ExecuteReader();
            while (readerLoc.Read())
            {
                locuri.Add(new LocRezervareViewModel
                {
                    IdLoc = (int)readerLoc["id_loc"],
                    NumeLoc = readerLoc["nume_loc"].ToString(),
                    EsteRezervat = Convert.ToBoolean(readerLoc["EsteRezervat"])
                });
            }

            return View(locuri);
        }

        // =============================
        // 4. Plata (GET)
        // =============================
        public IActionResult Plata(int id_program, int id_loc, int? id_rezervare = null)
        {
            var username = HttpContext.Session.GetString("Username");
            if (string.IsNullOrEmpty(username))
                return RedirectToAction("Login", "Account");

            using var conn = _db.GetConnection();
            conn.Open();

            object? cardSalvat = null;

            string sql = @"
                SELECT TOP 1 numar_card, nume_titular, data_expirare, cvv
                FROM CARD_BANCAR c
                JOIN UTILIZATOR u ON c.id_utilizator = u.id_utilizator
                WHERE u.username = @u AND c.este_salvat = 1
                ORDER BY c.este_implicit DESC, c.id_card DESC";

            using (var cmd = new SqlCommand(sql, conn))
            {
                cmd.Parameters.AddWithValue("@u", username);
                using var r = cmd.ExecuteReader();
                if (r.Read())
                {
                    cardSalvat = new
                    {
                        Numar = r["numar_card"].ToString(),
                        Titular = r["nume_titular"]?.ToString(),
                        Exp = ((DateTime)r["data_expirare"]).ToString("MM/yy"),
                        Cvv = r["cvv"].ToString()
                    };
                }
            }

            ViewBag.Pret = new SqlCommand("SELECT pret FROM PROGRAM WHERE id_program=@p", conn)
            { Parameters = { new("@p", id_program) } }.ExecuteScalar();

            ViewBag.IdProgram = id_program;
            ViewBag.IdLoc = id_loc;
            ViewBag.IdRezervare = id_rezervare;
            ViewBag.Card = cardSalvat;

            return View();
        }

        public IActionResult LocRezervatCuSucces(int id_program, int id_loc, int id_rezervare)
        {
            ViewBag.IdProgram = id_program;
            ViewBag.IdLoc = id_loc;
            ViewBag.IdRezervare = id_rezervare;
            return View();
        }
        public IActionResult AdminSpectacole()
        {
            List<Spectacol> spectacole = new();
            using var conn = _db.GetConnection();
            conn.Open();

            string query = "SELECT * FROM SPECTACOL ORDER BY id_spectacol DESC";

            using var cmd = new SqlCommand(query, conn);
            using var reader = cmd.ExecuteReader();
            while (reader.Read())
            {
                spectacole.Add(new Spectacol
                {
                    Id = (int)reader["id_spectacol"],
                    Titlu = reader["titlu"].ToString() ?? "",
                    DurataMin = (int)reader["durata_min"],
                    Descriere = reader["descriere"]?.ToString() ?? "",
                    ImaginePath = reader["imagine_path"]?.ToString() ?? "teatru_img.jpg"
                });
            }

            return View(spectacole);
        }

        [HttpGet]
        public IActionResult EditeazaSpectacol(int id)
        {
            Spectacol? s = null;
            using var conn = _db.GetConnection();
            conn.Open();

            string query = "SELECT * FROM SPECTACOL WHERE id_spectacol = @id";
            using var cmd = new SqlCommand(query, conn);
            cmd.Parameters.AddWithValue("@id", id);

            using var reader = cmd.ExecuteReader();
            if (reader.Read())
            {
                s = new Spectacol
                {
                    Id = (int)reader["id_spectacol"],
                    Titlu = reader["titlu"].ToString() ?? "",
                    DurataMin = (int)reader["durata_min"],
                    Descriere = reader["descriere"]?.ToString() ?? "",
                    ImaginePath = reader["imagine_path"]?.ToString() ?? "teatru_img.jpg"
                };
            }

            return View(s);
        }

        [HttpPost]
        public async Task<IActionResult> EditeazaSpectacol(Spectacol s, IFormFile? fisierImagine)
        {
            using var conn = _db.GetConnection();
            conn.Open();

            // 1. Preluăm imaginea veche dacă nu se încarcă una nouă
            string queryImg = "SELECT imagine_path FROM SPECTACOL WHERE id_spectacol = @id";
            string imagineVeche = new SqlCommand(queryImg, conn) { Parameters = { new("@id", s.Id) } }.ExecuteScalar()?.ToString() ?? "teatru_img.jpg";

            string numeImagine = imagineVeche;

            // 2. Dacă se încarcă o imagine nouă
            if (fisierImagine != null && fisierImagine.Length > 0)
            {
                numeImagine = Guid.NewGuid() + Path.GetExtension(fisierImagine.FileName);
                string path = Path.Combine(_env.WebRootPath, "images", "spectacole", numeImagine);
                using var stream = new FileStream(path, FileMode.Create);
                await fisierImagine.CopyToAsync(stream);
            }

            // 3. Update DB
            string updateSql = @"UPDATE SPECTACOL 
                         SET titlu=@t, durata_min=@d, descriere=@desc, imagine_path=@img 
                         WHERE id_spectacol=@id";

            using var cmd = new SqlCommand(updateSql, conn);
            cmd.Parameters.AddWithValue("@id", s.Id);
            cmd.Parameters.AddWithValue("@t", s.Titlu);
            cmd.Parameters.AddWithValue("@d", s.DurataMin);
            cmd.Parameters.AddWithValue("@desc", s.Descriere ?? (object)DBNull.Value);
            cmd.Parameters.AddWithValue("@img", numeImagine);
            cmd.ExecuteNonQuery();

            return RedirectToAction("AdminSpectacole");
        }

        [HttpPost]
        public IActionResult StergeSpectacol(int id)
        {
            using var conn = _db.GetConnection();
            conn.Open();

            string sql = "DELETE FROM SPECTACOL WHERE id_spectacol = @id";
            using var cmd = new SqlCommand(sql, conn);
            cmd.Parameters.AddWithValue("@id", id);
            cmd.ExecuteNonQuery();

            return RedirectToAction("AdminSpectacole");
        }

        public IActionResult AdaugaSpectacol()
        {
            // Returnează view-ul cu formularul pentru adăugarea unui spectacol
            return View();
        }

        [HttpPost]
        public async Task<IActionResult> AdaugaSpectacol(Spectacol s, IFormFile? fisierImagine)
        {
            string numeImagine = "teatru_img.jpg"; // imagine implicită

            // Dacă utilizatorul încarcă o imagine
            if (fisierImagine != null && fisierImagine.Length > 0)
            {
                // Generăm un nume unic pentru imagine
                numeImagine = Guid.NewGuid() + Path.GetExtension(fisierImagine.FileName);

                // Salvăm imaginea în folderul wwwroot/images/spectacole
                string caleImagine = Path.Combine(_env.WebRootPath, "images", "spectacole", numeImagine);
                using var stream = new FileStream(caleImagine, FileMode.Create);
                await fisierImagine.CopyToAsync(stream);
            }

            using var conn = _db.GetConnection();
            conn.Open();

            // Preluăm următorul ID disponibil
            int nextId = (int)new SqlCommand("SELECT ISNULL(MAX(id_spectacol), 0) + 1 FROM SPECTACOL", conn).ExecuteScalar();

            string sql = @"INSERT INTO SPECTACOL (id_spectacol, titlu, durata_min, descriere, imagine_path) 
                   VALUES (@id, @titlu, @durata, @descriere, @img)";

            using var cmd = new SqlCommand(sql, conn);
            cmd.Parameters.AddWithValue("@id", nextId);
            cmd.Parameters.AddWithValue("@titlu", s.Titlu);
            cmd.Parameters.AddWithValue("@durata", s.DurataMin);
            cmd.Parameters.AddWithValue("@descriere", s.Descriere ?? "");
            cmd.Parameters.AddWithValue("@img", numeImagine);
            cmd.ExecuteNonQuery();

            return RedirectToAction("AdminSpectacole");
        }


        // =============================
        // 5. Rezerva Loc (POST)
        // =============================
        [HttpPost]
        // ==========================================
        // REZERVA LOC (POST) - Rescris pentru stabilitate
        // ==========================================
        [HttpPost]
        public IActionResult RezervaLoc(int id_program, int id_loc, string numar_card, string cvv, int luna_exp, int an_exp, string nume_titular, string salveaza)
        {
            var username = HttpContext.Session.GetString("Username");
            if (string.IsNullOrEmpty(username)) return RedirectToAction("Login", "Account");

            // Construim data de expirare corect (ultima zi a lunii)
            DateTime dataExp = new DateTime(an_exp, luna_exp, 1).AddMonths(1).AddDays(-1);
            if (dataExp < DateTime.Now)
            {
                TempData["Eroare"] = "Cardul introdus este expirat.";
                return RedirectToAction("Plata", new { id_program, id_loc });
            }

            using var conn = _db.GetConnection();
            conn.Open();
            using var trans = conn.BeginTransaction();

            try
            {
                // 1. Obținem ID-ul utilizatorului
                int idU = Convert.ToInt32(new SqlCommand("SELECT id_utilizator FROM UTILIZATOR WHERE username=@u", conn, trans)
                { Parameters = { new("@u", username) } }.ExecuteScalar());

                // 2. Obținem prețul biletului
                decimal pret = Convert.ToDecimal(new SqlCommand("SELECT pret FROM PROGRAM WHERE id_program=@p", conn, trans)
                { Parameters = { new("@p", id_program) } }.ExecuteScalar());

                // 3. Verificăm cardul în tabelul BANCA
                int idCardBanca;
                decimal soldBanca;
                using (var cmdBanca = new SqlCommand("SELECT id_card_banca, sold FROM BANCA WHERE numar_card=@nr AND cvv=@cvv", conn, trans))
                {
                    cmdBanca.Parameters.AddWithValue("@nr", numar_card);
                    cmdBanca.Parameters.AddWithValue("@cvv", cvv);
                    using var reader = cmdBanca.ExecuteReader();
                    if (!reader.Read()) throw new Exception("Cardul nu a fost găsit în sistemul bancar sau datele sunt greșite.");

                    idCardBanca = (int)reader["id_card_banca"];
                    soldBanca = (decimal)reader["sold"];
                }

                if (soldBanca < pret) throw new Exception("Fonduri insuficiente.");

                // 4. Efectuăm plata (scădem din BANCA)
                new SqlCommand("UPDATE BANCA SET sold = sold - @p WHERE id_card_banca=@id", conn, trans)
                { Parameters = { new("@p", pret), new("@id", idCardBanca) } }.ExecuteNonQuery();

                // 5. Salvare card în profil (dacă s-a bifat "Salvează")
                int? idCardSalvat = null;
                // Checkbox-ul trimite "on" sau "true" în funcție de browser/setări
                if (salveaza == "true" || salveaza == "on")
                {
                    string sqlCard = @"
                IF NOT EXISTS (SELECT 1 FROM CARD_BANCAR WHERE numar_card=@nr AND id_utilizator=@u)
                BEGIN
                    INSERT INTO CARD_BANCAR (id_utilizator, numar_card, cvv, data_expirare, nume_titular, este_salvat, id_card_banca)
                    VALUES (@u, @nr, @cvv, @exp, @nom, 1, @idB);
                END
                SELECT id_card FROM CARD_BANCAR WHERE numar_card=@nr AND id_utilizator=@u;";

                    using var cmdC = new SqlCommand(sqlCard, conn, trans);
                    cmdC.Parameters.AddWithValue("@u", idU);
                    cmdC.Parameters.AddWithValue("@nr", numar_card);
                    cmdC.Parameters.AddWithValue("@cvv", cvv);
                    cmdC.Parameters.AddWithValue("@exp", dataExp);
                    cmdC.Parameters.AddWithValue("@nom", nume_titular ?? "");
                    cmdC.Parameters.AddWithValue("@idB", idCardBanca);
                    idCardSalvat = Convert.ToInt32(cmdC.ExecuteScalar());
                }

                // 6. Creăm rezervarea finală
                int idRez = Convert.ToInt32(new SqlCommand(@"
            INSERT INTO REZERVARE (id_utilizator, id_program, id_loc, id_card)
            VALUES (@u, @p, @l, @c);
            SELECT SCOPE_IDENTITY();", conn, trans)
                {
                    Parameters = {
                new("@u", idU), new("@p", id_program), new("@l", id_loc),
                new("@c", (object?)idCardSalvat ?? DBNull.Value)
            }
                }.ExecuteScalar());

                trans.Commit();
                return RedirectToAction("LocRezervatCuSucces", new { id_program, id_loc, id_rezervare = idRez });
            }
            catch (Exception ex)
            {
                trans.Rollback();
                TempData["Eroare"] = ex.Message;
                return RedirectToAction("Plata", new { id_program, id_loc });
            }
        }

        [HttpPost]
        public IActionResult StergeRezervare(int id_program, int id_loc)
        {
            var username = HttpContext.Session.GetString("Username");
            if (string.IsNullOrEmpty(username)) return RedirectToAction("Login", "Account");

            using var conn = _db.GetConnection();
            conn.Open();
            using var trans = conn.BeginTransaction();

            try
            {
                // 1. Căutăm biletul în baza de date folosind ProgramID, LocID și Username
                // Avem nevoie de id_rezervare (pentru delete) și pret/card (pentru refund)
                string sqlGetInfo = @"
            SELECT r.id_rezervare, r.id_card, p.pret, p.data 
            FROM REZERVARE r
            INNER JOIN PROGRAM p ON r.id_program = p.id_program
            INNER JOIN UTILIZATOR u ON r.id_utilizator = u.id_utilizator
            WHERE u.username = @u AND r.id_program = @p AND r.id_loc = @l";

                int? idRez = null;
                int? idCard = null;
                decimal pret = 0;
                DateTime dataSpectacol = DateTime.MaxValue;

                using (var cmd = new SqlCommand(sqlGetInfo, conn, trans))
                {
                    cmd.Parameters.AddWithValue("@u", username);
                    cmd.Parameters.AddWithValue("@p", id_program);
                    cmd.Parameters.AddWithValue("@l", id_loc);

                    using var reader = cmd.ExecuteReader();
                    if (reader.Read())
                    {
                        idRez = (int)reader["id_rezervare"];
                        idCard = reader["id_card"] != DBNull.Value ? (int)reader["id_card"] : null;
                        pret = (decimal)reader["pret"];
                        dataSpectacol = (DateTime)reader["data"];
                    }
                }

                // 2. Dacă biletul a fost găsit, procedăm la anulare
                if (idRez.HasValue)
                {
                    // REFUND: Verificăm dacă data spectacolului este în viitor
                    if (idCard.HasValue && DateTime.Now.Date < dataSpectacol.Date)
                    {
                        string sqlRefund = "UPDATE CARD_BANCAR SET sold = sold + @p WHERE id_card = @ic";
                        using var cmdRefund = new SqlCommand(sqlRefund, conn, trans);
                        cmdRefund.Parameters.AddWithValue("@p", pret);
                        cmdRefund.Parameters.AddWithValue("@ic", idCard.Value);
                        cmdRefund.ExecuteNonQuery();
                    }

                    // ȘTERGERE: Eliminăm rezervarea din tabelul REZERVARE
                    string sqlDel = "DELETE FROM REZERVARE WHERE id_rezervare = @id";
                    using var cmdDel = new SqlCommand(sqlDel, conn, trans);
                    cmdDel.Parameters.AddWithValue("@id", idRez.Value);
                    cmdDel.ExecuteNonQuery();

                    // Dacă totul a mers bine, salvăm modificările
                    trans.Commit();
                    TempData["Succes"] = "Rezervarea a fost anulată, iar banii au fost returnați pe card.";
                }
                else
                {
                    // Dacă nu s-a găsit biletul (nu ar trebui să se întâmple dacă datele din HTML sunt corecte)
                    trans.Rollback();
                    TempData["Eroare"] = "Nu am găsit rezervarea corespunzătoare în baza de date.";
                }
            }
            catch (Exception ex)
            {
                // În caz de eroare SQL (ex: constrângeri de cheie străină)
                trans.Rollback();
                TempData["Eroare"] = "Eroare la anulare: " + ex.Message;
            }

            // Redirect înapoi la pagina cu biletul
            return RedirectToAction("RezervarileMele", "Account");
        }
    }
}
