namespace AbbContentEditor.Models.Account
{
    public class EmailStatusResponse
    {
        public string Email { get; set; } = string.Empty;
        public bool EmailConfirmed { get; set; }
        /// <summary>UTC time from which a new confirmation email can be requested; null if it can be requested now.</summary>
        public DateTime? NextResendAvailableAt { get; set; }
        public int ResendIntervalMinutes { get; set; }
        /// <summary>False for accounts created with Google sign-in that never set a password.</summary>
        public bool HasPassword { get; set; }
        /// <summary>True if the account can sign in with Google.</summary>
        public bool GoogleLinked { get; set; }
    }
}
