using System.ComponentModel.DataAnnotations;

namespace AbbContentEditor.Models
{

    public class SiteRequestDto
    {
        public int Id { get; set; }
        [Required(ErrorMessage = "Email is required.")]
        [EmailAddress(ErrorMessage = "Invalid email format.")]
        public string Email { get; set; } = string.Empty;
        [Required(ErrorMessage = "Name is required.")]
        public string TheName { get; set; } = string.Empty;
        [Required(ErrorMessage = "Subject is required.")]
        public string Subject { get; set; } = string.Empty;
        public string? Question { get; set; }
        public DateTime Created  = DateTime.UtcNow;

    }
    public class SiteRequest
    {
        [Key]
        public int Id { get; set; }
        public string TheName { get; set; } = string.Empty;
        public string Email {get; set;} = string.Empty;
        public string Subject { get; set;} = string.Empty;
        public string Question { get; set;} = string.Empty;
        public DateTime Created { get; set; } = DateTime.UtcNow;
        public string Status { get; set; } = string.Empty;

    }
}
