namespace AbbContentEditor.Models.Account
{


    public class AuthenticationResponse
    {
        public UserDto User { get; set; } = null!;
        public string? AccessToken { get; set; }
        public string? RefreshToken { get; set; }
    }
}
