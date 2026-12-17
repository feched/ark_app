using System.Globalization;
using System.Security.Claims;
using API_ARK.DTOs;
using ARK_Domain.Entities;
using ARK_Infrastructure.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace API_ARK.Controllers;

/// <summary>
/// Сообщения преподавателей методистам. Хранятся в таблице note:
/// отправитель, получатель, текст, дата и признак прочтения.
/// </summary>
[ApiController]
[Route("api/[controller]")]
[Authorize]
public class NotesController : ControllerBase
{
    private const int StatusUnread = 0;
    private const int StatusRead = 1;

    private readonly AppDbContext _db;

    public NotesController(AppDbContext db)
    {
        _db = db;
    }

    /// <summary>Список методистов, которым преподаватель может написать.</summary>
    [Authorize(Roles = "Teacher")]
    [HttpGet("recipients")]
    public async Task<IActionResult> GetRecipients()
    {
        var recipients = await _db.Users
            .AsNoTracking()
            .Where(u => u.Role != null && u.Role.NameRole == "Methodologist")
            .OrderBy(u => u.LastName)
            .ThenBy(u => u.FirstName)
            .ToListAsync();

        return Ok(recipients
            .Select(u => new NoteRecipientDto
            {
                Id = u.Id,
                FullName = FormatName(u)
            })
            .ToList());
    }

    /// <summary>Отправка сообщения методисту.</summary>
    [Authorize(Roles = "Teacher")]
    [HttpPost]
    public async Task<IActionResult> Create([FromBody] CreateNoteRequest request)
    {
        var senderId = GetCurrentUserId();
        if (!senderId.HasValue)
            return Unauthorized(new { message = "Не удалось определить пользователя" });

        if (request.RecipientId <= 0)
            return BadRequest(new { message = "Выберите методиста" });

        if (string.IsNullOrWhiteSpace(request.Text))
            return BadRequest(new { message = "Введите текст сообщения" });

        var recipient = await _db.Users
            .AsNoTracking()
            .Include(u => u.Role)
            .FirstOrDefaultAsync(u => u.Id == request.RecipientId);
        if (recipient is null || recipient.Role?.NameRole != "Methodologist")
            return BadRequest(new { message = "Методист не найден" });

        var note = new Note
        {
            SenderId = senderId.Value,
            RecipientId = recipient.Id,
            Description = request.Text.Trim(),
            CreatedAt = DateTime.UtcNow,
            Status = StatusUnread
        };

        _db.Notes.Add(note);
        await _db.SaveChangesAsync();

        var created = await _db.Notes
            .AsNoTracking()
            .Include(n => n.Sender)
            .Include(n => n.Recipient)
            .FirstAsync(n => n.Id == note.Id);

        return StatusCode(StatusCodes.Status201Created, MapNote(created));
    }

    /// <summary>Входящие сообщения текущего методиста.</summary>
    [Authorize(Roles = "Methodologist,Admin")]
    [HttpGet("inbox")]
    public async Task<IActionResult> GetInbox()
    {
        var userId = GetCurrentUserId();
        if (!userId.HasValue)
            return Unauthorized(new { message = "Не удалось определить пользователя" });

        var notes = await _db.Notes
            .AsNoTracking()
            .Include(n => n.Sender)
            .Include(n => n.Recipient)
            .Where(n => n.RecipientId == userId.Value)
            .OrderByDescending(n => n.CreatedAt)
            .ThenByDescending(n => n.Id)
            .ToListAsync();

        return Ok(new NoteInboxDto
        {
            UnreadCount = notes.Count(n => n.Status == StatusUnread),
            Notes = notes.Select(MapNote).ToList()
        });
    }

    /// <summary>Отправленные сообщения текущего преподавателя.</summary>
    [Authorize(Roles = "Teacher")]
    [HttpGet("sent")]
    public async Task<IActionResult> GetSent()
    {
        var userId = GetCurrentUserId();
        if (!userId.HasValue)
            return Unauthorized(new { message = "Не удалось определить пользователя" });

        var notes = await _db.Notes
            .AsNoTracking()
            .Include(n => n.Sender)
            .Include(n => n.Recipient)
            .Where(n => n.SenderId == userId.Value)
            .OrderByDescending(n => n.CreatedAt)
            .ThenByDescending(n => n.Id)
            .ToListAsync();

        return Ok(notes.Select(MapNote).ToList());
    }

    /// <summary>Количество непрочитанных сообщений — для красной точки в шапке.</summary>
    [Authorize(Roles = "Methodologist,Admin")]
    [HttpGet("unread-count")]
    public async Task<IActionResult> GetUnreadCount()
    {
        var userId = GetCurrentUserId();
        if (!userId.HasValue)
            return Ok(new { count = 0 });

        var count = await _db.Notes
            .AsNoTracking()
            .CountAsync(n => n.RecipientId == userId.Value && n.Status == StatusUnread);

        return Ok(new { count });
    }

    /// <summary>Отметить сообщение прочитанным. Доступно только получателю.</summary>
    [Authorize(Roles = "Methodologist,Admin")]
    [HttpPost("{id:int}/read")]
    public async Task<IActionResult> MarkAsRead(int id)
    {
        var userId = GetCurrentUserId();
        if (!userId.HasValue)
            return Unauthorized(new { message = "Не удалось определить пользователя" });

        var note = await _db.Notes
            .FirstOrDefaultAsync(n => n.Id == id && n.RecipientId == userId.Value);
        if (note is null)
            return NotFound(new { message = "Сообщение не найдено" });

        if (note.Status != StatusRead)
        {
            note.Status = StatusRead;
            await _db.SaveChangesAsync();
        }

        return Ok(new { id = note.Id, isRead = true });
    }

    private int? GetCurrentUserId()
    {
        var rawId = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        return int.TryParse(rawId, NumberStyles.Integer, CultureInfo.InvariantCulture, out var id)
            ? id
            : null;
    }

    private static NoteDto MapNote(Note note) => new()
    {
        Id = note.Id,
        SenderId = note.SenderId,
        SenderName = note.Sender is null ? "Преподаватель" : FormatName(note.Sender),
        RecipientId = note.RecipientId,
        RecipientName = note.Recipient is null ? "Методист" : FormatName(note.Recipient),
        Text = note.Description ?? string.Empty,
        CreatedAt = note.CreatedAt,
        IsRead = note.Status == StatusRead
    };

    private static string FormatName(User user)
    {
        var initials = string.Join(" ", new[] { user.FirstName, user.Patronymic }
            .Where(part => !string.IsNullOrWhiteSpace(part))
            .Select(part => $"{char.ToUpperInvariant(part![0])}."));

        var name = $"{user.LastName} {initials}".Trim();
        return string.IsNullOrWhiteSpace(name) ? user.Login : name;
    }
}
