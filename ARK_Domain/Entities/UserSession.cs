namespace ARK_Domain.Entities
{
    /// <summary>
    /// Серверная сессия пользователя, привязанная к refresh-токену.
    /// В базе хранится только SHA-256 хэш токена, сам токен существует лишь у клиента.
    /// </summary>
    public class UserSession
    {
        public int Id { get; set; }
        public int UserId { get; set; }
        public User? User { get; set; }

        /// <summary>SHA-256 хэш refresh-токена в hex-формате.</summary>
        public string TokenHash { get; set; } = string.Empty;

        public DateTime ExpiryDate { get; set; }
        public bool IsRevoked { get; set; }
        public bool RememberMe { get; set; }
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
        public DateTime? RevokedAt { get; set; }

        /// <summary>Хэш токена, которым была заменена эта сессия при ротации.</summary>
        public string? ReplacedByTokenHash { get; set; }
    }
}
