using AbbContentEditor.Data;
using AbbContentEditor.Models;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using System.Globalization;

namespace AbbContentEditor.Services
{
    /// <summary>
    /// Account operations shared by the profile (AccountController) and the admin user management page:
    /// blocking, last-login tracking and deleting a user with all their data.
    /// </summary>
    public class UserAccountService
    {
        // Rows in Abb_UserTokens (LoginProvider = TokenProvider). The provider name is historical.
        public const string TokenProvider = "abb";
        public const string RefreshTokenName = "PasswordResetToken";
        public const string LastLoginName = "LastLoginAt";

        /// <summary>Lockout end used for a block by an admin. A fixed date, not DateTimeOffset.MaxValue, which PostgreSQL can't store exactly.</summary>
        private static readonly DateTimeOffset BlockedUntil = new(9999, 1, 1, 0, 0, 0, TimeSpan.Zero);

        private readonly UserManager<AbbAppUser> _userManager;
        private readonly AbbAppContext _context;

        public UserAccountService(UserManager<AbbAppUser> userManager, AbbAppContext context)
        {
            _userManager = userManager;
            _context = context;
        }

        public static bool IsBlocked(AbbAppUser user) =>
            user.LockoutEnd.HasValue && user.LockoutEnd.Value > DateTimeOffset.UtcNow;

        /// <summary>Blocks sign-in and ends the user's sessions (refresh token removed; access tokens are rejected on the next request).</summary>
        public async Task<IdentityResult> BlockAsync(AbbAppUser user)
        {
            if (!user.LockoutEnabled)
            {
                var enable = await _userManager.SetLockoutEnabledAsync(user, true);
                if (!enable.Succeeded) return enable;
            }

            var result = await _userManager.SetLockoutEndDateAsync(user, BlockedUntil);
            if (result.Succeeded)
            {
                await _userManager.RemoveAuthenticationTokenAsync(user, TokenProvider, RefreshTokenName);
                await _userManager.UpdateSecurityStampAsync(user);
            }
            return result;
        }

        public async Task<IdentityResult> UnblockAsync(AbbAppUser user)
        {
            var result = await _userManager.SetLockoutEndDateAsync(user, null);
            if (result.Succeeded)
            {
                await _userManager.ResetAccessFailedCountAsync(user);
            }
            return result;
        }

        public Task RecordLoginAsync(AbbAppUser user) =>
            _userManager.SetAuthenticationTokenAsync(user, TokenProvider, LastLoginName,
                DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture));

        public static DateTime? ParseUtc(string? value) =>
            DateTime.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var parsed)
                ? parsed.ToUniversalTime()
                : null;

        /// <summary>
        /// Deletes the user with all their data in one transaction: answer history (statistics), exercise sessions,
        /// word collections, countdown timer, then the user with roles, claims, logins and tokens.
        /// </summary>
        public async Task<IdentityResult> DeleteUserWithDataAsync(AbbAppUser user)
        {
            await using var transaction = await _context.Database.BeginTransactionAsync();

            var userId = user.Id;

            // Statistics: answers first, then the sessions they belong to
            await _context.WordHistories.Where(h => h.IdentityUserId == userId).ExecuteDeleteAsync();
            await _context.ExerciseSessions.Where(s => s.IdentityUserId == userId).ExecuteDeleteAsync();
            await _context.WordCollections.Where(c => EF.Property<string>(c, "AuthorId") == userId).ExecuteDeleteAsync();

            // The countdown timer uses the user's id as its key and has no foreign key
            if (Guid.TryParse(userId, out var countdownId))
            {
                await _context.Countdowns.Where(c => c.Id == countdownId).ExecuteDeleteAsync();
            }

            var result = await _userManager.DeleteAsync(user);
            if (result.Succeeded)
            {
                await transaction.CommitAsync();
            }
            else
            {
                await transaction.RollbackAsync();
            }
            return result;
        }
    }
}
