using ARK_Domain.Entities;
using ARK_Infrastructure.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace API_ARK.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    [Authorize(Roles = "Methodologist,Admin")]
    public class DisciplinesController : ControllerBase
    {
        private readonly AppDbContext _db;
        public DisciplinesController(AppDbContext db) { _db = db; }

        [HttpGet]
        public async Task<IActionResult> GetAll() =>
            Ok(await _db.Disciplines.Select(d => new { d.Id, d.NameDiscipline }).ToListAsync());

        [HttpPost]
        public async Task<IActionResult> Create([FromBody] Discipline newDisc)
        {
            _db.Disciplines.Add(newDisc);
            await _db.SaveChangesAsync();
            return Ok(newDisc);
        }
    }
}
