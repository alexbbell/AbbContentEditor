namespace AbbContentEditor.Models.Account
{
    public class EmailStatusResponse
    {
        public string Email { get; set; } = string.Empty;
        public bool EmailConfirmed { get; set; }
        /// <summary>UTC time from which a new confirmation email can be requested; null if it can be requested now.</summary>
        public DateTime? NextResendAvailableAt { get; set; }
        public int ResendIntervalMinutes { get; set; }
    }
}
