namespace AbbContentEditor.Models.Account
{
    /// <summary>A row of the admin user management page.</summary>
    public class AdminUserDto
    {
        public string Id { get; set; } = string.Empty;
        public string Email { get; set; } = string.Empty;
        public string? FirstName { get; set; }
        public string? LastName { get; set; }
        public bool EmailConfirmed { get; set; }
        public List<string> Roles { get; set; } = new();
        /// <summary>Registration time (UTC); null for users created before it was recorded.</summary>
        public DateTime? CreatedAt { get; set; }
        /// <summary>Last successful login (UTC); null if the user hasn't logged in since it was recorded.</summary>
        public DateTime? LastLoginAt { get; set; }
        public bool IsBlocked { get; set; }
        public bool GoogleLinked { get; set; }
    }
}
