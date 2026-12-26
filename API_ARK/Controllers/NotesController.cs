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
/// Уведомления преподавателей методистам. Хранятся в таблице note:
/// отправитель, получатель, текст, дата, статус (0 — не прочитано,
/// 1 — прочитано, 2 — выполнено/архив) и необязательный контекст отмены занятия.
/// Статус 2 («выполнено») переносит уведомление в архив; в архиве статус
/// клиенту не отдаётся (Status = null, ShowStatus = false).
/// Администратор — расширенный методист: видит и обрабатывает все уведомления.
/// </summary>
[ApiController]
[Route("api/[controller]")]
[Authorize]
public class NotesController : ControllerBase
{
    private const int StatusUnread = 0;
    private const int StatusRead = 1;
    private const int StatusDone = 2;

    private const string KindMessage = "message";
    private const string KindCancelLesson = "cancel_lesson";

    private readonly AppDbContext _db;

    public NotesController(AppDbContext db)
    {
        _db = db;
    }

    private bool IsAdmin => User.IsInRole("Admin");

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

    /// <summary>
    /// Отправка уведомления методисту. Для отмены занятия можно передать
    /// Kind = "cancel_lesson" и контекст (дата, номер пары, группа).
    /// Старый формат запроса (RecipientId + Text) поддерживается.
    /// </summary>
    [Authorize(Roles = "Teacher")]
    [HttpPost]
    public async Task<IActionResult> Create([FromBody] CreateNoteRequest request)
    {
        var senderId = GetCurrentUserId();
        if (!senderId.HasValue)
            return Unauthorized(new { message = "Не удалось определить пользователя" });

        if (request.RecipientId <= 0)
            return BadRequest(new { message = "Выберите методиста" });

        var kind = NormalizeKind(request.Kind);
        if (kind is null)
            return BadRequest(new { message = "Неизвестный тип уведомления" });

        var text = (request.Text ?? string.Empty).Trim();
        var lessonNumber = NullIfEmpty(request.LessonNumber);
        var groupName = NullIfEmpty(request.GroupName);

        if (string.IsNullOrWhiteSpace(text))
        {
            // Для отмены пары текст можно не вводить — соберём его из контекста.
            if (kind == KindCancelLesson &&
                (request.LessonDate.HasValue || lessonNumber is not null || groupName is not null))
            {
                text = BuildCancelLessonText(request.LessonDate, lessonNumber, groupName);
            }
            else
            {
                return BadRequest(new { message = "Введите текст сообщения" });
            }
        }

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
            Description = text,
            CreatedAt = DateTime.UtcNow,
            Status = StatusUnread,
            Kind = kind,
            LessonDate = request.LessonDate,
            LessonNumber = lessonNumber,
            GroupName = groupName
        };

        _db.Notes.Add(note);
        await _db.SaveChangesAsync();

        var created = await _db.Notes
            .AsNoTracking()
            .Include(n => n.Sender)
            .Include(n => n.Recipient)
            .FirstAsync(n => n.Id == note.Id);

        // Только что созданное уведомление активно — статус показывается.
        return StatusCode(StatusCodes.Status201Created, MapNote(created));
    }

    /// <summary>
    /// Входящие уведомления. Методист видит адресованные ему; администратор —
    /// все входящие уведомления преподавателей (методистам и администраторам).
    /// archived=false (по умолчанию) — активные (не прочитано / прочитано),
    /// archived=true — архив (выполненные), статус в архиве не отдаётся.
    /// </summary>
    [Authorize(Roles = "Methodologist,Admin")]
    [HttpGet("inbox")]
    public async Task<IActionResult> GetInbox([FromQuery] bool archived = false)
    {
        var userId = GetCurrentUserId();
        if (!userId.HasValue)
            return Unauthorized(new { message = "Не удалось определить пользователя" });

        var query = VisibleInboxQuery(userId.Value).AsNoTracking();

        // Счётчики считаем по всей видимой области, чтобы клиент видел
        // и непрочитанные, и размер архива независимо от выбранной секции.
        var all = await query
            .Include(n => n.Sender)
            .Include(n => n.Recipient)
            .Include(n => n.Recipient).ThenInclude(r => r!.Role)
            .ToListAsync();

        var visible = archived
            ? all.Where(n => n.Status == StatusDone)
            : all.Where(n => n.Status != StatusDone);

        var ordered = visible
            .OrderByDescending(n => n.CreatedAt)
            .ThenByDescending(n => n.Id)
            .ToList();

        return Ok(new NoteInboxDto
        {
            UnreadCount = all.Count(n => n.Status == StatusUnread),
            ArchivedCount = all.Count(n => n.Status == StatusDone),
            Archived = archived,
            Notes = ordered.Select(n => MapNote(n, showStatus: !archived)).ToList()
        });
    }

    /// <summary>
    /// Отправленные уведомления текущего преподавателя.
    /// Без параметра — все уведомления со статусами (Не прочитано / Прочитано / Выполнено).
    /// archived=true — архивная секция (только выполненные), статус не отдаётся.
    /// </summary>
    [Authorize(Roles = "Teacher")]
    [HttpGet("sent")]
    public async Task<IActionResult> GetSent([FromQuery] bool? archived = null)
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

        var archiveOnly = archived == true;
        var filtered = archiveOnly
            ? notes.Where(n => n.Status == StatusDone)
            : notes;

        return Ok(filtered
            .Select(n => MapNote(n, showStatus: !archiveOnly))
            .ToList());
    }

    /// <summary>
    /// Количество непрочитанных уведомлений — для красной точки в шапке.
    /// Методист — адресованные ему, администратор — все в его видимой области.
    /// </summary>
    [Authorize(Roles = "Methodologist,Admin")]
    [HttpGet("unread-count")]
    public async Task<IActionResult> GetUnreadCount()
    {
        var userId = GetCurrentUserId();
        if (!userId.HasValue)
            return Ok(new { count = 0 });

        var count = await VisibleInboxQuery(userId.Value)
            .AsNoTracking()
            .CountAsync(n => n.Status == StatusUnread);

        return Ok(new { count });
    }

    /// <summary>
    /// Отметить уведомление прочитанным. Методист — только адресованное ему,
    /// администратор — любое. Уже выполненное уведомление не меняет статус.
    /// </summary>
    [Authorize(Roles = "Methodologist,Admin")]
    [HttpPost("{id:int}/read")]
    public async Task<IActionResult> MarkAsRead(int id)
    {
        var userId = GetCurrentUserId();
        if (!userId.HasValue)
            return Unauthorized(new { message = "Не удалось определить пользователя" });

        var note = await FindActionableNoteAsync(id, userId.Value);
        if (note is null)
            return NotFound(new { message = "Сообщение не найдено" });

        if (note.Status == StatusUnread)
        {
            note.Status = StatusRead;
            await _db.SaveChangesAsync();
        }

        return Ok(new { id = note.Id, isRead = true, status = note.Status, isArchived = note.Status == StatusDone });
    }

    /// <summary>
    /// Отметить уведомление выполненным (статус 2). Оно уходит в архив.
    /// Методист — только адресованное ему, администратор — любое.
    /// </summary>
    [Authorize(Roles = "Methodologist,Admin")]
    [HttpPost("{id:int}/complete")]
    public async Task<IActionResult> Complete(int id)
    {
        var userId = GetCurrentUserId();
        if (!userId.HasValue)
            return Unauthorized(new { message = "Не удалось определить пользователя" });

        var note = await FindActionableNoteAsync(id, userId.Value);
        if (note is null)
            return NotFound(new { message = "Сообщение не найдено" });

        if (note.Status != StatusDone)
        {
            note.Status = StatusDone;
            note.CompletedAt = DateTime.UtcNow;
            note.CompletedBy = userId.Value;
            await _db.SaveChangesAsync();
        }

        return Ok(new
        {
            id = note.Id,
            status = StatusDone,
            isArchived = true,
            completedAt = note.CompletedAt
        });
    }

    /// <summary>
    /// Видимая область входящих: администратор видит все входящие уведомления
    /// преподавателей (получатель — методист или администратор), методист —
    /// только адресованные ему.
    /// </summary>
    private IQueryable<Note> VisibleInboxQuery(int userId)
    {
        var query = _db.Notes.AsQueryable();
        if (IsAdmin)
        {
            return query.Where(n =>
                n.Recipient != null &&
                n.Recipient.Role != null &&
                (n.Recipient.Role.NameRole == "Methodologist" ||
                 n.Recipient.Role.NameRole == "Admin"));
        }

        return query.Where(n => n.RecipientId == userId);
    }

    /// <summary>
    /// Находит уведомление, доступное для действия: методисту — только своё,
    /// администратору — любое.
    /// </summary>
    private Task<Note?> FindActionableNoteAsync(int id, int userId)
    {
        var query = _db.Notes.AsQueryable();
        if (!IsAdmin)
            query = query.Where(n => n.RecipientId == userId);

        return query.FirstOrDefaultAsync(n => n.Id == id);
    }

    private int? GetCurrentUserId()
    {
        var rawId = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        return int.TryParse(rawId, NumberStyles.Integer, CultureInfo.InvariantCulture, out var id)
            ? id
            : null;
    }

    private static NoteDto MapNote(Note note, bool showStatus = true)
    {
        var isArchived = note.Status == StatusDone;
        // Статус скрывается только в архивной секции (showStatus = false).
        // В обычном списке отправленных преподаватель видит все три статуса.
        var statusVisible = showStatus;

        return new NoteDto
        {
            Id = note.Id,
            SenderId = note.SenderId,
            SenderName = note.Sender is null ? "Преподаватель" : FormatName(note.Sender),
            RecipientId = note.RecipientId,
            RecipientName = note.Recipient is null ? "Методист" : FormatName(note.Recipient),
            Text = note.Description ?? string.Empty,
            CreatedAt = note.CreatedAt,
            IsRead = note.Status >= StatusRead,
            Status = statusVisible ? note.Status : null,
            StatusLabel = statusVisible ? StatusLabelOf(note.Status) : string.Empty,
            ShowStatus = statusVisible,
            IsArchived = isArchived,
            CompletedAt = note.CompletedAt,
            CompletedBy = note.CompletedBy,
            Kind = string.IsNullOrWhiteSpace(note.Kind) ? KindMessage : note.Kind!,
            LessonDate = note.LessonDate,
            LessonNumber = note.LessonNumber,
            GroupName = note.GroupName
        };
    }

    private static string StatusLabelOf(int status) => status switch
    {
        StatusRead => "Прочитано",
        StatusDone => "Выполнено",
        _ => "Не прочитано"
    };

    private static string? NormalizeKind(string? kind)
    {
        if (string.IsNullOrWhiteSpace(kind))
            return KindMessage;

        var normalized = kind.Trim().ToLowerInvariant();
        return normalized is KindMessage or KindCancelLesson ? normalized : null;
    }

    private static string? NullIfEmpty(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static string BuildCancelLessonText(DateOnly? date, string? lessonNumber, string? groupName)
    {
        var parts = new List<string>();
        if (date.HasValue)
            parts.Add(date.Value.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture));
        if (lessonNumber is not null)
            parts.Add($"{lessonNumber} пара");
        if (groupName is not null)
            parts.Add($"группа {groupName}");

        return "Отмена занятия: " + string.Join(", ", parts);
    }

    private static string FormatName(User user)
    {
        var initials = string.Join(" ", new[] { user.FirstName, user.Patronymic }
            .Where(part => !string.IsNullOrWhiteSpace(part))
            .Select(part => $"{char.ToUpperInvariant(part![0])}."));

        var name = $"{user.LastName} {initials}".Trim();
        return string.IsNullOrWhiteSpace(name) ? user.Login : name;
    }
}
