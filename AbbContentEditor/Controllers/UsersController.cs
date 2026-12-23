using AbbContentEditor.Data;
using AbbContentEditor.Helpers;
using AbbContentEditor.Models;
using AbbContentEditor.Models.Enums;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Primitives;
using System.ComponentModel.DataAnnotations;
using System.Net;

namespace AbbContentEditor.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    // Admin-only: these endpoints read and change other users' accounts (passwords, roles)
    [Authorize(Roles = "Admin")]
    public class UsersController : ControllerBase
    {
        private readonly UserManager<AbbAppUser> _userManager;
        private readonly SignInManager<AbbAppUser> _signInManager;
        private readonly ILogger<AccountController> _logger;
        private readonly JWTSettings _options;
        private readonly ITokenManager _tokenManager;
        private readonly AbbAppContext _abbAppContext;
        private readonly IUserStore<AbbAppUser> _userStore;

        private readonly PasswordHasher<IdentityUser> _passwordHasher = new PasswordHasher<IdentityUser>();
        public UsersController(IOptions<JWTSettings> optAccess, UserManager<AbbAppUser> userManager,
                        SignInManager<AbbAppUser> signInManager, ILogger<AccountController> logger,
                        ITokenManager tokenManager, AbbAppContext abbAppContext, 
                        IUserStore<AbbAppUser> userStore, 
                        AbbAppContext context)
        {
            _userManager = userManager;
            _logger = logger;
            _signInManager = signInManager;
            _options = optAccess.Value;
            _tokenManager = tokenManager;
            _abbAppContext = abbAppContext;
            _abbAppContext = context;
            _userStore = userStore;
        }


        [HttpGet("Userlist")]
        public List<UserDto> GetUserList()
        {

            var users = _userManager.Users.ToList();
            var usersDto = users.Select(u => u.ToDto()).ToList();
            return usersDto;
        }


        //[Authorize(Roles = "Guest")]
        [HttpGet("getinfo/")]
        [HttpGet("getinfo/{username}")]
        //[Authorize]
        public async Task<string> GetUserInfo(string username)
        {
            //var user = HttpContext.User;
            //var user = await _userManager.FindByNameAsync(User.Identity.Name);
            var user = (string.IsNullOrEmpty(username)) ? await _userManager.FindByNameAsync(User.Identity?.Name ?? string.Empty) :
                await _userManager.FindByNameAsync(username);
            if (user == null) return "User not found";
            await _userManager.AddToRoleAsync(user, UserRoles.Admin.ToString());
            var roles = await _userManager.GetRolesAsync(user);

            if (roles.FirstOrDefault(x => x.Equals(UserRoles.Admin.ToString())) != null)
            {
                return $"{user.UserName} {String.Join(", ", roles.ToArray())}";
            }

            string resilt = $"No gutest: {user.UserName}: {nameof(UserRoles.Guest)}";
            return resilt;
        }


        [HttpGet("newuser")]
        public async Task<ActionResult<string>> CreateNewUser(string username)
        {
            //var user = HttpContext.User;
            //var user = await _userManager.FindByNameAsync(User.Identity.Name);
            var userExists = await _userManager.FindByNameAsync(User.Identity?.Name ?? string.Empty);
            if (userExists  != null) return BadRequest($"User {userExists.UserName} already exists");


            //IdentityUser user = CreateUser();
            AbbAppUser user = Activator.CreateInstance<AbbAppUser>();
            user.UserName = "alexey2@beliaeff.ru";
            
            user.Email = "alexey2@beliaeff.ru";

            //_passwordHasher.HashPassword(user, Environment.GetEnvironmentVariable("DEFAULTPASS"));
            user.PasswordHash = _passwordHasher.HashPassword(user, "Ab1236523652");
            await _userStore.SetUserNameAsync(user, user.UserName, CancellationToken.None);
            await _userStore.SetUserNameAsync(user, user.UserName, CancellationToken.None);
            // await _emailStore.SetEmailAsync(user, Input.Email, CancellationToken.None);
            var result = await _userManager.CreateAsync(user);// "Ab123456789#");

            if(result.Succeeded)
            {
                return Ok($"user {user.UserName} is created");

            } else
            {
                string errors = String.Empty;
                foreach (var error in result.Errors)
                {
                    errors += error.Description;
                }
                return BadRequest(errors);
            }
        }


        private IdentityUser CreateUser()
        {
            try
            {
                return Activator.CreateInstance<IdentityUser>();
            }
            catch
            {
                throw new InvalidOperationException($"Can't create an instance of '{nameof(IdentityUser)}'. " +
                    $"Ensure that '{nameof(IdentityUser)}' is not an abstract class and has a parameterless constructor, or alternatively " +
                    $"override the register page in /Areas/Identity/Pages/Account/Register.cshtml");
            }
        }

        public class SendEmailRequest
        {
            [Required, EmailAddress]
            public string Email { get; set; } = string.Empty;

            [Required, MaxLength(200)]
            public string Subject { get; set; } = string.Empty;

            [Required, MaxLength(10000)]
            public string Message { get; set; } = string.Empty;
        }

        /// <summary>Sends a plain-text message to the given address. Admin-only.</summary>
        // POST: api/Users/email
        [HttpPost("email")]
        [Authorize(Roles = "Admin")]
        public async Task<IActionResult> SendEmail([FromBody] SendEmailRequest request,
            [FromServices] IEmailService emailService, CancellationToken cancellationToken)
        {
            // Message is plain text: encode it so it can't inject markup, keep line breaks.
            var html = WebUtility.HtmlEncode(request.Message).ReplaceLineEndings("<br>");

            try
            {
                await emailService.SendEmailAsync(request.Email, request.Subject, html, cancellationToken);
                return Ok(new { message = "Email sent.", to = request.Email });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Sending email to {Recipient} failed", request.Email);
                return StatusCode(StatusCodes.Status502BadGateway,
                    new { message = "Sending failed.", to = request.Email, error = ex.GetType().Name, detail = ex.Message });
            }
        }
    }
}
