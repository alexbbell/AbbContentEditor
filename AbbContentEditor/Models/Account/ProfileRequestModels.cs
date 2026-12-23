using System.ComponentModel.DataAnnotations;

namespace AbbContentEditor.Models.Account
{
    public class ChangePasswordRequestModel
    {
        [Required]
        public string CurrentPassword { get; set; } = string.Empty;

        [Required, MinLength(6)]
        public string NewPassword { get; set; } = string.Empty;
    }

    public class DeleteAccountRequestModel
    {
        /// <summary>Current password, asked again so a stolen or forgotten session can't delete the account.</summary>
        [Required]
        public string Password { get; set; } = string.Empty;
    }
}
