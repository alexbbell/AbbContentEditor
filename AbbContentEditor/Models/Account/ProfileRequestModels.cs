using System.ComponentModel.DataAnnotations;

namespace AbbContentEditor.Models.Account
{
    public class ChangePasswordRequestModel
    {
        /// <summary>Required when the account already has a password; empty for Google-only accounts setting their first password.</summary>
        public string? CurrentPassword { get; set; }

        [Required, MinLength(6)]
        public string NewPassword { get; set; } = string.Empty;
    }

    /// <summary>
    /// Re-authentication for deleting an account, so a stolen or forgotten session can't delete it:
    /// the current password, or for accounts without a password, a fresh Google ID token.
    /// </summary>
    public class DeleteAccountRequestModel
    {
        public string? Password { get; set; }
        public string? GoogleIdToken { get; set; }
    }

    public class GoogleLoginRequestModel
    {
        /// <summary>The "credential" (ID token) returned by the Google Identity Services button.</summary>
        [Required]
        public string IdToken { get; set; } = string.Empty;
    }
}
