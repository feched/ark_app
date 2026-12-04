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
    public class CabinetsController : ControllerBase
    {
        private readonly AppDbContext _db;
        public CabinetsController(AppDbContext db) { _db = db; }

        [HttpGet]
        public async Task<IActionResult> GetAll()
        {
            var cabinets = await _db.Cabinets
                .Include(c => c.Corpus)
                .Include(c => c.TypeCabinet)
                .Select(c => new
                {
                    Id = c.Id,
                    NumCab = c.NumCab,
                    CorpusName = c.Corpus != null ? c.Corpus.NameCorpus : "Не указан",
                    TypeName = c.TypeCabinet != null ? c.TypeCabinet.NameTypeCabinet : "Не указан"
                })
                .ToListAsync();

            return Ok(cabinets);
        }

        [HttpPost]
        public async Task<IActionResult> Create([FromBody] Cabinet newCab)
        {
            // На время тестов, если корпус не передан, ставим null (в БД это разрешено)
            _db.Cabinets.Add(newCab);
            await _db.SaveChangesAsync();
            return Ok(newCab);
        }
    }
}