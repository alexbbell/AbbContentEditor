namespace AbbContentEditor.Models.Enums
{
    public enum UserRoles
    {
        Guest,
        Contributor,
        Admin,
        /// <summary>Registered user who has not confirmed the email address yet. Replaced by Guest after confirmation.</summary>
        UnconfirmedEmail
    }
}
