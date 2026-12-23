using AbbContentEditor.Data;
using AbbContentEditor.Models;
using AbbContentEditor.Models.Account;
using AbbContentEditor.Models.Enums;
using AbbContentEditor.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace AbbContentEditor.Controllers
{
    /// <summary>
    /// User management for administrators: list users, block/unblock and delete them with all their data.
    /// Admin accounts and the caller's own account can't be blocked or deleted here.
    /// </summary>
    [Route("api/[controller]")]
    [ApiController]
    [Authorize(Roles = "Admin")]
    public class AdminUsersController : ControllerBase
    {
        private const string GoogleProvider = "Google";

        private readonly UserManager<AbbAppUser> _userManager;
        private readonly AbbAppContext _context;
        private readonly UserAccountService _userAccountService;
        private readonly ILogger<AdminUsersController> _logger;

        public AdminUsersController(UserManager<AbbAppUser> userManager, AbbAppContext context,
            UserAccountService userAccountService, ILogger<AdminUsersController> logger)
        {
            _userManager = userManager;
            _context = context;
            _userAccountService = userAccountService;
            _logger = logger;
        }

        // GET: api/AdminUsers
        [HttpGet]
        public async Task<ActionResult<List<AdminUserDto>>> GetUsers()
        {
            var users = await _context.Users.AsNoTracking()
                .Select(u => new { u.Id, u.Email, u.FirstName, u.LastName, u.EmailConfirmed, u.RegDate, u.LockoutEnd })
                .ToListAsync();

            var rolesByUser = (await (from ur in _context.UserRoles
                                      join r in _context.Roles on ur.RoleId equals r.Id
                                      select new { ur.UserId, r.Name }).ToListAsync())
                .GroupBy(x => x.UserId)
                .ToDictionary(g => g.Key, g => g.Select(x => x.Name!).OrderBy(n => n).ToList());

            var lastLogins = (await _context.UserTokens.AsNoTracking()
                    .Where(t => t.LoginProvider == UserAccountService.TokenProvider && t.Name == UserAccountService.LastLoginName)
                    .Select(t => new { t.UserId, t.Value })
                    .ToListAsync())
                .ToDictionary(t => t.UserId, t => UserAccountService.ParseUtc(t.Value));

            var googleUsers = (await _context.UserLogins.AsNoTracking()
                    .Where(l => l.LoginProvider == GoogleProvider)
                    .Select(l => l.UserId)
                    .ToListAsync())
                .ToHashSet();

            var now = DateTimeOffset.UtcNow;
            var result = users
                .Select(u => new AdminUserDto
                {
                    Id = u.Id,
                    Email = u.Email ?? string.Empty,
                    FirstName = u.FirstName,
                    LastName = u.LastName,
                    EmailConfirmed = u.EmailConfirmed,
                    Roles = rolesByUser.GetValueOrDefault(u.Id) ?? new List<string>(),
                    // RegDate wasn't set for early registrations: they have the default value
                    CreatedAt = u.RegDate == default ? null : DateTime.SpecifyKind(u.RegDate, DateTimeKind.Utc),
                    LastLoginAt = lastLogins.GetValueOrDefault(u.Id),
                    IsBlocked = u.LockoutEnd.HasValue && u.LockoutEnd.Value > now,
                    GoogleLinked = googleUsers.Contains(u.Id)
                })
                .OrderByDescending(u => u.CreatedAt ?? DateTime.MinValue)
                .ThenBy(u => u.Email)
                .ToList();

            return Ok(result);
        }

        // POST: api/AdminUsers/{id}/block
        [HttpPost("{id}/block")]
        public async Task<IActionResult> Block(string id)
        {
            var (user, error) = await FindManageableUserAsync(id);
            if (user == null) return error!;

            var result = await _userAccountService.BlockAsync(user);
            if (!result.Succeeded) return Failed("block", user, result);

            _logger.LogInformation("Admin {Admin} blocked user {Email}", User.Identity?.Name, user.Email);
            return Ok(new { Message = $"{user.Email} has been blocked." });
        }

        // POST: api/AdminUsers/{id}/unblock
        [HttpPost("{id}/unblock")]
        public async Task<IActionResult> Unblock(string id)
        {
            var (user, error) = await FindManageableUserAsync(id);
            if (user == null) return error!;

            var result = await _userAccountService.UnblockAsync(user);
            if (!result.Succeeded) return Failed("unblock", user, result);

            _logger.LogInformation("Admin {Admin} unblocked user {Email}", User.Identity?.Name, user.Email);
            return Ok(new { Message = $"{user.Email} has been unblocked." });
        }

        // DELETE: api/AdminUsers/{id}
        [HttpDelete("{id}")]
        public async Task<IActionResult> Delete(string id)
        {
            var (user, error) = await FindManageableUserAsync(id);
            if (user == null) return error!;

            try
            {
                var result = await _userAccountService.DeleteUserWithDataAsync(user);
                if (!result.Succeeded) return Failed("delete", user, result);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Admin {Admin} failed to delete user {Email}", User.Identity?.Name, user.Email);
                return StatusCode(StatusCodes.Status500InternalServerError,
                    new { Message = "Could not delete the user. Please try again later." });
            }

            _logger.LogInformation("Admin {Admin} deleted user {Email}", User.Identity?.Name, user.Email);
            return Ok(new { Message = $"{user.Email} and all their data have been deleted." });
        }

        /// <summary>Finds the target user and refuses admins and the caller's own account.</summary>
        private async Task<(AbbAppUser? user, IActionResult? error)> FindManageableUserAsync(string id)
        {
            var user = await _userManager.FindByIdAsync(id);
            if (user == null)
            {
                return (null, NotFound(new { Message = "User not found." }));
            }

            if (string.Equals(user.UserName, User.Identity?.Name, StringComparison.OrdinalIgnoreCase))
            {
                return (null, BadRequest(new { Message = "You can't block or delete your own account here." }));
            }

            if (await _userManager.IsInRoleAsync(user, UserRoles.Admin.ToString()))
            {
                return (null, BadRequest(new { Message = "Administrator accounts can't be blocked or deleted." }));
            }

            return (user, null);
        }

        private IActionResult Failed(string action, AbbAppUser user, IdentityResult result)
        {
            _logger.LogError("Admin {Admin} failed to {Action} user {Email}: {Errors}", User.Identity?.Name, action,
                user.Email, string.Join(", ", result.Errors.Select(e => e.Description)));
            return StatusCode(StatusCodes.Status500InternalServerError,
                new { Message = $"Could not {action} the user. Please try again later." });
        }
    }
}
