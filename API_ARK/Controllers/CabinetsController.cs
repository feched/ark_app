using API_ARK.DTOs;
using API_ARK.Services;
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
        public async Task<IActionResult> GetAll([FromQuery] int? corpusId)
        {
            var query = _db.Cabinets
                .AsNoTracking()
                .Include(c => c.Corpus)
                .Include(c => c.TypeCabinet)
                .AsQueryable();

            if (corpusId.HasValue)
                query = query.Where(c => c.CorpusId == corpusId.Value);

            var cabinets = await query
                .OrderBy(c => c.NumCab)
                .Select(c => new
                {
                    Id = c.Id,
                    NumCab = c.NumCab,
                    CorpusId = c.CorpusId,
                    CorpusName = c.Corpus != null ? c.Corpus.NameCorpus : "Не указан",
                    TypeCabinetId = c.TypeCabinetId,
                    TypeName = c.TypeCabinet != null ? c.TypeCabinet.NameTypeCabinet : "Не указан"
                })
                .ToListAsync();

            return Ok(cabinets);
        }

        [AllowAnonymous]
        [HttpGet("types")]
        public async Task<IActionResult> GetTypes() =>
            Ok(await _db.TypeCabinets
                .AsNoTracking()
                .OrderBy(t => t.NameTypeCabinet)
                .Select(t => new { t.Id, t.NameTypeCabinet })
                .ToListAsync());

        [Authorize(Roles = "Admin")]
        [HttpGet("{id:int}/dependencies")]
        public async Task<IActionResult> GetDependencies(int id)
        {
            var cabinet = await _db.Cabinets.AsNoTracking().FirstOrDefaultAsync(c => c.Id == id);
            if (cabinet is null)
                return NotFound(new { message = "Кабинет не найден" });

            var entries = await _db.ScheduleEntries.CountAsync(e => e.CabinetId == id);
            return Ok(DependencyHelper.Build(("уроков в расписании", entries)));
        }

        [Authorize(Roles = "Admin")]
        [HttpPost]
        public async Task<IActionResult> Create([FromBody] CabinetRequest request)
        {
            var error = await ValidateAsync(request, null);
            if (error is not null)
                return BadRequest(new { message = error });

            var cabinet = new Cabinet
            {
                NumCab = request.NumCab.Trim(),
                CorpusId = NormalizeId(request.CorpusId),
                TypeCabinetId = NormalizeId(request.TypeCabinetId)
            };

            _db.Cabinets.Add(cabinet);
            await _db.SaveChangesAsync();
            return Ok(cabinet);
        }

        [Authorize(Roles = "Admin")]
        [HttpPut("{id:int}")]
        public async Task<IActionResult> Update(int id, [FromBody] CabinetRequest request)
        {
            var cabinet = await _db.Cabinets.FirstOrDefaultAsync(c => c.Id == id);
            if (cabinet is null)
                return NotFound(new { message = "Кабинет не найден" });

            var error = await ValidateAsync(request, id);
            if (error is not null)
                return BadRequest(new { message = error });

            cabinet.NumCab = request.NumCab.Trim();
            cabinet.CorpusId = NormalizeId(request.CorpusId);
            cabinet.TypeCabinetId = NormalizeId(request.TypeCabinetId);

            await _db.SaveChangesAsync();
            return Ok(cabinet);
        }

        [Authorize(Roles = "Admin")]
        [HttpDelete("{id:int}")]
        public async Task<IActionResult> Delete(int id, [FromQuery] bool cascade = false)
        {
            var cabinet = await _db.Cabinets.FirstOrDefaultAsync(c => c.Id == id);
            if (cabinet is null)
                return NotFound(new { message = "Кабинет не найден" });

            var entries = await _db.ScheduleEntries.CountAsync(e => e.CabinetId == id);
            if (entries > 0 && !cascade)
                return Conflict(DependencyHelper.Build(("уроков в расписании", entries)));

            if (entries > 0)
            {
                var related = await _db.ScheduleEntries.Where(e => e.CabinetId == id).ToListAsync();
                _db.ScheduleEntries.RemoveRange(related);
            }

            _db.Cabinets.Remove(cabinet);
            await _db.SaveChangesAsync();
            return NoContent();
        }

        private async Task<string?> ValidateAsync(CabinetRequest request, int? excludedId)
        {
            if (string.IsNullOrWhiteSpace(request.NumCab))
                return "Номер кабинета обязателен";

            var corpusId = NormalizeId(request.CorpusId);
            if (corpusId.HasValue && !await _db.Corpus.AnyAsync(c => c.Id == corpusId.Value))
                return "Корпус не найден";

            var typeId = NormalizeId(request.TypeCabinetId);
            if (typeId.HasValue && !await _db.TypeCabinets.AnyAsync(t => t.Id == typeId.Value))
                return "Тип кабинета не найден";

            var number = request.NumCab.Trim();
            var normalized = number.ToLower();
            // Номер кабинета сравниваем без учёта регистра и пробелов.
            var duplicate = await _db.Cabinets.AnyAsync(c =>
                c.NumCab.Trim().ToLower() == normalized &&
                c.CorpusId == corpusId &&
                (!excludedId.HasValue || c.Id != excludedId.Value));

            return duplicate ? "Кабинет с таким номером уже существует в этом корпусе" : null;
        }

        private static int? NormalizeId(int? id) => id is > 0 ? id : null;
    }
}
