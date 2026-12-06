namespace API_ARK.DTOs
{
    public class LoginRequest
    {
        public string Login { get; set; } = string.Empty;
        public string Password { get; set; } = string.Empty;

        /// <summary>
        /// true — сессия запоминается на 30 дней, false — на одну смену (8 часов).
        /// </summary>
        public bool RememberMe { get; set; }
    }
}
