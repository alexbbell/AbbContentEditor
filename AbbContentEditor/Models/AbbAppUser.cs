using Microsoft.AspNetCore.Identity;

namespace AbbContentEditor.Models
{
    // I don't really need if I use this model later
    public class AbbAppUser : IdentityUser
    {
        public string? FirstName { get; set; }
        public string? LastName { get; set; }

        public DateTime RegDate { get; set; }
        public Roles? Role { get; set; }

    }

    public class UserDto
    {
        public Guid Id { get; set; }
        public string Name { get; set; } = string.Empty;
        public string UserName { get; set; } = string.Empty;
        public string Email { get; set; } = string.Empty;
        public bool TwoFactorEnabled { get; set; }
    }


    public class CreateUserModel : UserDto
    {
        public new Guid? Id { get; set; }
        
        public string Password { get; set; } = string.Empty;
        public string ConfirmPassword { get; set; } = string.Empty;
        public string? ErrorText { get; set; }
        public CreateUserModel()
        {
            ErrorText = (Password != ConfirmPassword) ? "Passowods do not match" : String.Empty;
        }
    }
    public class UpdateUserModel : UserDto
    {
        public new Guid? Id { get; set; }

        public new string UserName { get; set; } = string.Empty;

    }


    public enum Roles
    {
        Guest,
        User,
        Admin,
    }

}
