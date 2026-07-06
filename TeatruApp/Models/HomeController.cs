using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using System.Diagnostics;
using TeatruApp.Data;
using TeatruApp.Models;

namespace TeatruApp.Controllers;

public class HomeController : Controller
{
    private readonly ILogger<HomeController> _logger;
    private readonly DatabaseHelper _db;
    private readonly IWebHostEnvironment _env;

    public HomeController(ILogger<HomeController> logger, IConfiguration configuration, IWebHostEnvironment webHostEnvironment)
    {
        _logger = logger;
        _db = new DatabaseHelper(configuration.GetConnectionString("TeatruDev"));
        _env = webHostEnvironment;
    }

    public IActionResult Index() => View();
    public IActionResult Privacy() => View();
    public IActionResult DespreNoi() => View();

    public IActionResult Repertoriu()
    {
        // Cream lista de spectacole
        List<Spectacol> spectacole = new List<Spectacol>();

        using var conn = _db.GetConnection();
        conn.Open();

        // Query SQL corect cu CASE pentru ordinea dorita
        string querySql = @"
        SELECT id_spectacol, titlu, durata_min, descriere, imagine_path
        FROM SPECTACOL
        ORDER BY 
            CASE id_spectacol
                WHEN 10 THEN 1
                WHEN 5 THEN 2
                WHEN 6 THEN 3
                WHEN 8 THEN 4
                WHEN 7 THEN 5
                WHEN 1 THEN 6
                ELSE 100
            END, titlu ASC;";

        using var cmd = new SqlCommand(querySql, conn);
        using var reader = cmd.ExecuteReader();
        while (reader.Read())
        {
            spectacole.Add(new Spectacol
            {
                Id = (int)reader["id_spectacol"],
                Titlu = reader["titlu"]?.ToString() ?? "",
                DurataMin = (int)reader["durata_min"],
                Descriere = reader["descriere"]?.ToString() ?? "",
                ImaginePath = reader["imagine_path"]?.ToString() ?? "teatru_img.jpg"
            });
        }

        return View(spectacole);
    }



    // =========================================
    // 2. REZERVARE (Lista programelor)
    // =========================================
    public IActionResult Rezervare(string search, DateTime? dataSpectacol)
    {
        var user = HttpContext.Session.GetString("Username");
        if (string.IsNullOrEmpty(user)) return RedirectToAction("Login", "Account");

        List<SpectacolProgramViewModel> program = [];
        using var conn = _db.GetConnection();
        conn.Open();
        string query = @"SELECT p.id_program, s.titlu, p.data, p.ora, sa.nume_sala, p.pret 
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
            program.Add(new()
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

    // =========================================
    // 3. SELECȚIE LOCURI
    // =========================================
    public IActionResult RezervaLocuri(int id_program)
    {
        var user = HttpContext.Session.GetString("Username");
        if (string.IsNullOrEmpty(user)) return RedirectToAction("Login", "Account");

        List<LocRezervareViewModel> locuri = [];
        ViewBag.IdProgram = id_program;

        using var conn = _db.GetConnection();
        conn.Open();
        string query = @"SELECT l.id_loc, l.nume_loc, 
                        CASE WHEN r.id_rezervare IS NULL THEN 0 ELSE 1 END AS EsteRezervat
                        FROM LOC l
                        INNER JOIN SALA s ON l.id_sala = s.id_sala
                        INNER JOIN PROGRAM p ON s.id_sala = p.id_sala
                        LEFT JOIN REZERVARE r ON l.id_loc = r.id_loc AND r.id_program = @id_p
                        WHERE p.id_program = @id_p";

        using var cmd = new SqlCommand(query, conn);
        cmd.Parameters.AddWithValue("@id_p", id_program);
        using var reader = cmd.ExecuteReader();
        while (reader.Read())
        {
            locuri.Add(new()
            {
                IdLoc = (int)reader["id_loc"],
                NumeLoc = reader["nume_loc"].ToString(),
                EsteRezervat = Convert.ToBoolean(reader["EsteRezervat"])
            });
        }
        return View(locuri);
    }

    // =========================================
    // 4. PLATA (GET)
    // =========================================
    [HttpGet]
    public IActionResult Plata(int id_program, int id_loc)
    {
        var username = HttpContext.Session.GetString("Username");
        if (string.IsNullOrEmpty(username)) return RedirectToAction("Login", "Account");

        using var conn = _db.GetConnection();
        conn.Open();

        dynamic card = null;
        string queryCard = @"SELECT TOP 1 * FROM CARD_BANCAR c 
                             JOIN UTILIZATOR u ON c.id_utilizator = u.id_utilizator 
                             WHERE u.username = @u AND c.este_salvat = 1
                             ORDER BY c.este_implicit DESC, c.id_card DESC";

        using (var cmd = new SqlCommand(queryCard, conn))
        {
            cmd.Parameters.AddWithValue("@u", username);
            using var r = cmd.ExecuteReader();
            if (r.Read())
            {
                card = new
                {
                    Numar = r["numar_card"].ToString(),
                    Titular = r["nume_titular"] != DBNull.Value ? r["nume_titular"].ToString() : "",
                    Exp = r["data_expirare"].ToString(),
                    Cvv = r["cvv"].ToString()
                };
            }
        }

        ViewBag.Pret = new SqlCommand($"SELECT pret FROM PROGRAM WHERE id_program = {id_program}", conn).ExecuteScalar();
        ViewBag.IdProgram = id_program;
        ViewBag.IdLoc = id_loc;
        ViewBag.Card = card;

        return View();
    }
    // În HomeController.cs

    [HttpPost]
    public IActionResult RezervaLoc(int id_program, int id_loc, string numar_card, string cvv, string nume_titular, string data_exp, string salveaza)
    {
        var username = HttpContext.Session.GetString("Username");
        if (string.IsNullOrEmpty(username)) return RedirectToAction("Login", "Account");

        using var conn = _db.GetConnection();
        conn.Open();
        using var sqlTrans = conn.BeginTransaction();

        try
        {
            int idU = (int)new SqlCommand("SELECT id_utilizator FROM UTILIZATOR WHERE username = @u", conn, sqlTrans)
            { Parameters = { new("@u", username) } }.ExecuteScalar();

            // Salvare/Update Card și obținere ID
            string upsert = @"IF EXISTS (SELECT 1 FROM CARD_BANCAR WHERE numar_card = @nr AND id_utilizator = @idU)
                            UPDATE CARD_BANCAR SET nume_titular = @n, data_expirare = @e, cvv = @c, este_salvat = @s WHERE numar_card = @nr AND id_utilizator = @idU
                          ELSE 
                            INSERT INTO CARD_BANCAR (id_utilizator, numar_card, cvv, data_expirare, sold, nume_titular, este_salvat, este_implicit) 
                            VALUES (@idU, @nr, @c, @e, 1000.00, @n, @s, 0);
                          SELECT id_card FROM CARD_BANCAR WHERE numar_card = @nr AND id_utilizator = @idU;";

            using var cmdC = new SqlCommand(upsert, conn, sqlTrans);
            cmdC.Parameters.AddWithValue("@nr", numar_card);
            cmdC.Parameters.AddWithValue("@n", nume_titular);
            cmdC.Parameters.AddWithValue("@c", cvv);
            cmdC.Parameters.AddWithValue("@e", data_exp);
            cmdC.Parameters.AddWithValue("@idU", idU);
            cmdC.Parameters.AddWithValue("@s", salveaza == "true" ? 1 : 0);
            int idCard = Convert.ToInt32(cmdC.ExecuteScalar());

            decimal pret = (decimal)new SqlCommand("SELECT pret FROM PROGRAM WHERE id_program = @p", conn, sqlTrans)
            { Parameters = { new("@p", id_program) } }.ExecuteScalar();

            // Plată
            new SqlCommand("UPDATE CARD_BANCAR SET sold = sold - @p WHERE id_card = @id", conn, sqlTrans)
            { Parameters = { new("@p", pret), new("@id", idCard) } }.ExecuteNonQuery();

            // INSERARE REZERVARE (Crucial: id_card trebuie să fie idCard-ul obținut mai sus)
            string insertRez = "INSERT INTO REZERVARE (id_utilizator, id_program, id_loc, id_card) VALUES (@u, @p, @l, @ic)";
            using var cmdRez = new SqlCommand(insertRez, conn, sqlTrans);
            cmdRez.Parameters.AddWithValue("@u", idU);
            cmdRez.Parameters.AddWithValue("@p", id_program);
            cmdRez.Parameters.AddWithValue("@l", id_loc);
            cmdRez.Parameters.AddWithValue("@ic", idCard);
            cmdRez.ExecuteNonQuery();

            sqlTrans.Commit();
            return RedirectToAction("LocRezervatCuSucces", new { id_program, id_loc });
        }
        catch (Exception ex)
        {
            sqlTrans.Rollback();
            TempData["Eroare"] = ex.Message;
            return RedirectToAction("Plata", new { id_program, id_loc });
        }
    }

    [HttpPost]
    public IActionResult StergeRezervare(int id_program, int id_loc)
    {
        var username = HttpContext.Session.GetString("Username");
        using var conn = _db.GetConnection();
        conn.Open();
        using var sqlTrans = conn.BeginTransaction();

        try
        {
            // 1. Verificăm dacă merită refund (data curentă < data spectacol)
            string checkSql = @"SELECT r.id_card, p.pret, p.data 
                            FROM REZERVARE r 
                            JOIN PROGRAM p ON r.id_program = p.id_program 
                            JOIN UTILIZATOR u ON r.id_utilizator = u.id_utilizator
                            WHERE u.username = @u AND r.id_program = @p AND r.id_loc = @l";

            int? idCard = null;
            decimal pret = 0;
            DateTime dataSpectacol = DateTime.MaxValue;

            using (var cmd = new SqlCommand(checkSql, conn, sqlTrans))
            {
                cmd.Parameters.AddWithValue("@u", username);
                cmd.Parameters.AddWithValue("@p", id_program);
                cmd.Parameters.AddWithValue("@l", id_loc);
                using var reader = cmd.ExecuteReader();
                if (reader.Read())
                {
                    idCard = reader["id_card"] != DBNull.Value ? (int?)reader["id_card"] : null;
                    pret = (decimal)reader["pret"];
                    dataSpectacol = (DateTime)reader["data"];
                }
            }

            // 2. Refund dacă spectacolul este în viitor
            if (DateTime.Now.Date < dataSpectacol.Date && idCard.HasValue)
            {
                new SqlCommand("UPDATE CARD_BANCAR SET sold = sold + @p WHERE id_card = @id", conn, sqlTrans)
                { Parameters = { new("@p", pret), new("@id", idCard.Value) } }.ExecuteNonQuery();
            }

            // 3. Ștergere rezervare
            new SqlCommand(@"DELETE r FROM REZERVARE r 
                         JOIN UTILIZATOR u ON r.id_utilizator = u.id_utilizator 
                         WHERE u.username = @u AND r.id_program = @p AND r.id_loc = @l", conn, sqlTrans)
            { Parameters = { new("@u", username), new("@p", id_program), new("@l", id_loc) } }.ExecuteNonQuery();

            sqlTrans.Commit();
            return RedirectToAction("RezervarileMele", "Account");
        }
        catch { sqlTrans.Rollback(); return RedirectToAction("RezervarileMele", "Account"); }
    }
    // =========================================
    // 7. ADMINISTRARE SPECTACOLE
    // =========================================
    public IActionResult AdminSpectacole()
    {
        var tip = HttpContext.Session.GetString("TipUtilizator");
        if (tip != "admin") return RedirectToAction("Index");

        List<Spectacol> spectacole = [];
        using var conn = _db.GetConnection();
        conn.Open();
        using var cmd = new SqlCommand("SELECT id_spectacol, titlu, durata_min, descriere, imagine_path FROM SPECTACOL ORDER BY id_spectacol DESC", conn);
        using var reader = cmd.ExecuteReader();
        while (reader.Read())
        {
            spectacole.Add(new()
            {
                Id = (int)reader["id_spectacol"],
                Titlu = reader["titlu"].ToString(),
                DurataMin = (int)reader["durata_min"],
                Descriere = reader["descriere"]?.ToString(),
                ImaginePath = reader["imagine_path"]?.ToString() ?? "teatru_img.jpg"
            });
        }
        return View(spectacole);
    }

    [HttpPost]
    public async Task<IActionResult> AdaugaSpectacol(Spectacol s, IFormFile? fisierImagine)
    {
        string numeImagine = "teatru_img.jpg";
        if (fisierImagine != null && fisierImagine.Length > 0)
        {
            string folder = Path.Combine(_env.WebRootPath, "images", "spectacole");
            if (!Directory.Exists(folder)) Directory.CreateDirectory(folder);
            numeImagine = Guid.NewGuid().ToString() + Path.GetExtension(fisierImagine.FileName);
            using var stream = new FileStream(Path.Combine(folder, numeImagine), FileMode.Create);
            await fisierImagine.CopyToAsync(stream);
        }

        using var conn = _db.GetConnection();
        conn.Open();
        int nextId = (int)new SqlCommand("SELECT ISNULL(MAX(id_spectacol), 0) + 1 FROM SPECTACOL", conn).ExecuteScalar();
        using var cmd = new SqlCommand("INSERT INTO SPECTACOL (id_spectacol, titlu, durata_min, descriere, imagine_path) VALUES (@id, @t, @d, @desc, @img)", conn);
        cmd.Parameters.AddWithValue("@id", nextId);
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
        new SqlCommand("DELETE FROM SPECTACOL WHERE id_spectacol = @id", conn) { Parameters = { new("@id", id) } }.ExecuteNonQuery();
        return RedirectToAction("AdminSpectacole");
    }

    [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
    public IActionResult Error() => View(new ErrorViewModel { RequestId = Activity.Current?.Id ?? HttpContext.TraceIdentifier });
}