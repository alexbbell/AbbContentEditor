using AbbContentEditor.Data;
using AbbContentEditor.Helpers;
using AbbContentEditor.Models;
using AbbContentEditor.Models.Account;
using AbbContentEditor.Models.Enums;
using AbbContentEditor.Services;
using Google.Apis.Auth;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using System.Globalization;
using System.Security.Claims;
using System.Security.Cryptography;
using System.IdentityModel.Tokens.Jwt;
using System.Text;

namespace AbbContentEditor.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    public class AccountController : ControllerBase
    {
        // Refresh token storage key in Abb_UserTokens. The name is historical; kept so existing rows still match.
        private const string RefreshTokenProvider = "abb";
        private const string RefreshTokenName = "PasswordResetToken";
        // Time (UTC, round-trip format) the last confirmation email was sent, stored in Abb_UserTokens.
        private const string ConfirmationSentAtName = "ConfirmationEmailSentAt";
        private static readonly TimeSpan ConfirmationResendInterval = TimeSpan.FromMinutes(30);
        // Provider name for Google logins in Abb_UserLogins
        private const string GoogleProvider = "Google";
        private const string BlockedMessage = "Your account has been blocked. Please contact the site administrator.";

        private readonly UserManager<AbbAppUser> _userManager;
        private readonly SignInManager<AbbAppUser> _signInManager;
        private readonly ILogger<AccountController> _logger;
        private readonly JWTSettings _options;
        private readonly ITokenManager _tokenManager;
        private readonly AbbAppContext _abbAppContext;
        private readonly ITurnstileService _turnstileService;
        private readonly UserAccountService _userAccountService;
        private readonly IEmailService _emailService;
        private readonly IConfiguration _configuration;

        public AccountController(
            IOptions<JWTSettings> optAccess,
            UserManager<AbbAppUser> userManager,
            SignInManager<AbbAppUser> signInManager,
            ILogger<AccountController> logger,
            ITokenManager tokenManager,
            AbbAppContext abbAppContext,
            ITurnstileService turnstileService,
            UserAccountService userAccountService,
            IEmailService emailService,
            IConfiguration configuration)
        {
            _userManager = userManager;
            _logger = logger;
            _signInManager = signInManager;
            _options = optAccess.Value;
            _tokenManager = tokenManager;
            _abbAppContext = abbAppContext;
            _turnstileService = turnstileService;
            _userAccountService = userAccountService;
            _emailService = emailService;
            _configuration = configuration;
        }

        [HttpPost]
        [AllowAnonymous]
        [Route("RegisterUser")]
        public async Task<IActionResult> Register([FromBody] RegisterRequestModel model)
        {
            if (!ModelState.IsValid)
            {
                return BadRequest(ModelState);
            }

            try
            {
                var user = new AbbAppUser
                {
                    UserName = model.Email,
                    Email = model.Email,
                    RegDate = DateTime.UtcNow
                };

                var createResult = await _userManager.CreateAsync(user, model.Password);
                if (!createResult.Succeeded)
                {
                    var errors = string.Join(", ", createResult.Errors.Select(e => e.Description));
                    _logger.LogWarning("User registration failed for {Email}: {Errors}", model.Email, errors);

                    return BadRequest(new ProblemDetails
                    {
                        Status = StatusCodes.Status400BadRequest,
                        Title = "Registration Failed",
                        Detail = errors
                    });
                }

                var roleResult = await _userManager.AddToRoleAsync(user, UserRoles.UnconfirmedEmail.ToString());
                if (!roleResult.Succeeded)
                {
                    await _userManager.DeleteAsync(user);

                    var roleErrors = string.Join(", ", roleResult.Errors.Select(e => e.Description));
                    _logger.LogError("Role assignment failed for {Email}: {Errors}", model.Email, roleErrors);

                    return BadRequest(new ProblemDetails
                    {
                        Status = StatusCodes.Status400BadRequest,
                        Title = "Registration Failed",
                        Detail = "Could not assign default role to user."
                    });
                }

                _logger.LogInformation("User {Email} successfully registered.", model.Email);

                // Trigger Email Confirmation. The account is kept even if sending fails:
                // the user can log in and request a new confirmation email from the profile page.
                try
                {
                    await SendEmailRegistrationAsync(user);
                }
                catch (Exception emailEx)
                {
                    _logger.LogError(emailEx, "Failed to send confirmation email to {Email}.", model.Email);
                    return Ok(new
                    {
                        Message = "User registered successfully, but the confirmation email could not be sent. " +
                                  "Please log in and request a new confirmation email from your profile."
                    });
                }

                return Ok(new
                {
                    Message = "User registered successfully. Please check your email to confirm registration. " +
                              "You can already log in; if the email doesn't arrive, request a new one from your profile."
                });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "An unhandled exception occurred while registering user {Email}", model.Email);

                return StatusCode(StatusCodes.Status500InternalServerError, new ProblemDetails
                {
                    Status = StatusCodes.Status500InternalServerError,
                    Title = "Server Error",
                    Detail = "An unexpected error occurred. Please try again later."
                });
            }
        }

        /// <summary>
        /// Validates email confirmation token sent via email link.
        /// </summary>
        [HttpGet]
        [AllowAnonymous]
        [Route("ConfirmEmail")]
        public async Task<IActionResult> ConfirmEmail([FromQuery] string userId, [FromQuery] string code)
        {
            const string invalidLinkMessage = "This confirmation link is invalid or has expired.";

            if (string.IsNullOrEmpty(userId) || string.IsNullOrEmpty(code))
            {
                return BadRequest(new { Message = invalidLinkMessage });
            }

            var user = await _userManager.FindByIdAsync(userId);
            if (user == null)
            {
                return BadRequest(new { Message = invalidLinkMessage });
            }

            if (await _userManager.IsEmailConfirmedAsync(user))
            {
                await SyncEmailConfirmationRoleAsync(user);
                return Ok(new { Message = "Your email is already confirmed." });
            }

            // Decode base64url encoded token
            string decodedCode;
            try
            {
                decodedCode = Encoding.UTF8.GetString(WebEncoders.Base64UrlDecode(code));
            }
            catch (FormatException)
            {
                return BadRequest(new { Message = invalidLinkMessage });
            }

            var result = await _userManager.ConfirmEmailAsync(user, decodedCode);
            if (!result.Succeeded)
            {
                _logger.LogWarning("Email confirmation failed for {Email}: {Errors}",
                    user.Email, string.Join(", ", result.Errors.Select(e => e.Description)));
                return BadRequest(new { Message = invalidLinkMessage });
            }

            await SyncEmailConfirmationRoleAsync(user);
            await _userManager.RemoveAuthenticationTokenAsync(user, RefreshTokenProvider, ConfirmationSentAtName);

            return Ok(new { Message = "Email confirmed successfully." });
        }

        /// <summary>
        /// Email confirmation status of the logged-in user, for the profile page.
        /// </summary>
        [HttpGet]
        [Authorize]
        [Route("EmailStatus")]
        public async Task<IActionResult> EmailStatus()
        {
            var user = await _userManager.FindByNameAsync(User.Identity?.Name ?? string.Empty);
            if (user == null)
            {
                return Unauthorized();
            }

            var confirmed = await _userManager.IsEmailConfirmedAsync(user);
            var nextResendAt = confirmed ? null : await GetNextConfirmationResendAtAsync(user);

            return Ok(new EmailStatusResponse
            {
                Email = user.Email ?? string.Empty,
                EmailConfirmed = confirmed,
                NextResendAvailableAt = nextResendAt,
                ResendIntervalMinutes = (int)ConfirmationResendInterval.TotalMinutes,
                HasPassword = await _userManager.HasPasswordAsync(user),
                GoogleLinked = (await _userManager.GetLoginsAsync(user)).Any(l => l.LoginProvider == GoogleProvider)
            });
        }

        /// <summary>
        /// Sends a new confirmation email to the logged-in user. Allowed once per <see cref="ConfirmationResendInterval"/>.
        /// </summary>
        [HttpPost]
        [Authorize]
        [Route("ResendConfirmationEmail")]
        public async Task<IActionResult> ResendConfirmationEmail()
        {
            var user = await _userManager.FindByNameAsync(User.Identity?.Name ?? string.Empty);
            if (user == null)
            {
                return Unauthorized();
            }

            if (await _userManager.IsEmailConfirmedAsync(user))
            {
                await SyncEmailConfirmationRoleAsync(user);
                return BadRequest(new { Message = "Your email is already confirmed." });
            }

            var nextResendAt = await GetNextConfirmationResendAtAsync(user);
            if (nextResendAt != null)
            {
                var wait = nextResendAt.Value - DateTime.UtcNow;
                Response.Headers.RetryAfter = ((int)Math.Ceiling(wait.TotalSeconds)).ToString();
                return StatusCode(StatusCodes.Status429TooManyRequests, new
                {
                    Message = $"You can request a new confirmation email in {(int)Math.Ceiling(wait.TotalMinutes)} min.",
                    NextResendAvailableAt = nextResendAt
                });
            }

            try
            {
                await SendEmailRegistrationAsync(user);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to resend confirmation email to {Email}", user.Email);
                return StatusCode(StatusCodes.Status500InternalServerError,
                    new { Message = "Could not send the confirmation email. Please try again later." });
            }

            return Ok(new
            {
                Message = "A new confirmation email has been sent.",
                NextResendAvailableAt = DateTime.UtcNow.Add(ConfirmationResendInterval)
            });
        }

        /// <summary>
        /// Changes the password of the logged-in user. Requires the current password, except for accounts
        /// created with Google that have no password yet: for them this sets the first password.
        /// </summary>
        [HttpPost]
        [Authorize]
        [Route("ChangePassword")]
        public async Task<IActionResult> ChangePassword([FromBody] ChangePasswordRequestModel model)
        {
            if (!ModelState.IsValid)
            {
                return BadRequest(ModelState);
            }

            var user = await _userManager.FindByNameAsync(User.Identity?.Name ?? string.Empty);
            if (user == null)
            {
                return Unauthorized();
            }

            var hasPassword = await _userManager.HasPasswordAsync(user);
            if (hasPassword && string.IsNullOrEmpty(model.CurrentPassword))
            {
                return BadRequest(new { Message = "Please enter your current password." });
            }

            var result = hasPassword
                ? await _userManager.ChangePasswordAsync(user, model.CurrentPassword!, model.NewPassword)
                : await _userManager.AddPasswordAsync(user, model.NewPassword);
            if (!result.Succeeded)
            {
                var message = result.Errors.Any(e => e.Code == nameof(IdentityErrorDescriber.PasswordMismatch))
                    ? "The current password is incorrect."
                    : string.Join(" ", result.Errors.Select(e => e.Description));
                return BadRequest(new { Message = message });
            }

            _logger.LogInformation("User {Email} {Action} the password.", user.Email, hasPassword ? "changed" : "set");
            return Ok(new
            {
                Message = hasPassword
                    ? "Your password has been changed."
                    : "Your password has been set. You can now also log in with your email and password."
            });
        }

        /// <summary>
        /// Deletes the logged-in user's account with all their data: word collections, exercise sessions,
        /// answer history (statistics), countdown timer, roles and tokens. Requires the current password,
        /// or for accounts without a password, a fresh Google ID token of the linked Google account.
        /// </summary>
        [HttpDelete]
        [Authorize]
        [Route("DeleteAccount")]
        public async Task<IActionResult> DeleteAccount([FromBody] DeleteAccountRequestModel model)
        {
            if (!ModelState.IsValid)
            {
                return BadRequest(ModelState);
            }

            var user = await _userManager.FindByNameAsync(User.Identity?.Name ?? string.Empty);
            if (user == null)
            {
                return Unauthorized();
            }

            if (await _userManager.HasPasswordAsync(user))
            {
                if (string.IsNullOrEmpty(model.Password) || !await _userManager.CheckPasswordAsync(user, model.Password))
                {
                    return BadRequest(new { Message = "The password is incorrect." });
                }
            }
            else
            {
                // Google-only account: the user confirms by signing in with the linked Google account again
                var payload = string.IsNullOrEmpty(model.GoogleIdToken) ? null : await ValidateGoogleIdTokenAsync(model.GoogleIdToken);
                var linkedGoogleIds = (await _userManager.GetLoginsAsync(user))
                    .Where(l => l.LoginProvider == GoogleProvider)
                    .Select(l => l.ProviderKey);
                if (payload == null || !linkedGoogleIds.Contains(payload.Subject))
                {
                    return BadRequest(new { Message = "Please confirm with the Google account you sign in with." });
                }
            }

            // Don't let the site lose its administrators through the profile page
            if (await _userManager.IsInRoleAsync(user, UserRoles.Admin.ToString()))
            {
                return BadRequest(new { Message = "Administrator accounts can't be deleted from the profile page." });
            }

            try
            {
                var deleteResult = await _userAccountService.DeleteUserWithDataAsync(user);
                if (!deleteResult.Succeeded)
                {
                    _logger.LogError("Deleting account {Email} failed: {Errors}",
                        user.Email, string.Join(", ", deleteResult.Errors.Select(e => e.Description)));
                    return StatusCode(StatusCodes.Status500InternalServerError,
                        new { Message = "Could not delete the account. Please try again later." });
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Deleting account {Email} failed", user.Email);
                return StatusCode(StatusCodes.Status500InternalServerError,
                    new { Message = "Could not delete the account. Please try again later." });
            }

            _logger.LogInformation("User {Email} deleted their account.", user.Email);
            return Ok(new { Message = "Your account and all your data have been deleted." });
        }

        /// <summary>
        /// Endpoint matching front-end call to `/Account/Forgotten`. Verifies Cloudflare CAPTCHA and emails password reset token.
        /// </summary>
        [HttpPost]
        [AllowAnonymous]
        [Route("Forgotten")]
        public async Task<IActionResult> Forgotten([FromBody] ForgottenPasswordRequestModel model)
        {
            if (!ModelState.IsValid)
            {
                return BadRequest(ModelState);
            }

            // 1. Verify Cloudflare Turnstile token
            var clientIp = HttpContext.Connection.RemoteIpAddress?.ToString();
            bool isCaptchaValid = await _turnstileService.VerifyTokenAsync(model.TurnstileToken, clientIp);

            if (!isCaptchaValid)
            {
                return BadRequest(new { Message = "CAPTCHA verification failed. Please try again." });
            }

            // 2. Locate user
            var user = await _userManager.FindByEmailAsync(model.Email);

            // To prevent account enumeration attacks, always return OK even if user is not found
            if (user == null || !(await _userManager.IsEmailConfirmedAsync(user)))
            {
                return Ok(new { Message = "If an account with that email exists, reset instructions have been sent." });
            }

            // 3. Generate Password Reset Token
            var token = await _userManager.GeneratePasswordResetTokenAsync(user);
            var encodedToken = WebEncoders.Base64UrlEncode(Encoding.UTF8.GetBytes(token));

            // 4. Construct Link (Points to React Frontend Reset Password Page)
            var resetLink = $"{GetFrontendBaseUrl()}/reset-password?email={Uri.EscapeDataString(user.Email!)}&code={encodedToken}";

            // 5. Send email. Failures are logged but not reported to the client to avoid account enumeration.
            try
            {
                var safeUrl = System.Net.WebUtility.HtmlEncode(resetLink);
                var body = BuildEmailBody(
                    "Reset your password",
                    "We received a request to reset the password for your ABWords account. Click the button below to choose a new password.",
                    "Reset password",
                    safeUrl,
                    "If you didn't request a password reset, you can ignore this email. Your password won't change.");

                await _emailService.SendEmailAsync(user.Email!, "Reset your ABWords password", body);
                _logger.LogInformation("Password reset email sent to {Email}", user.Email);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to send password reset email to {Email}", user.Email);
            }

            return Ok(new { Message = "If an account with that email exists, reset instructions have been sent." });
        }

        /// <summary>
        /// Endpoint to execute the actual password reset using the token.
        /// </summary>
        [HttpPost]
        [AllowAnonymous]
        [Route("ResetPassword")]
        public async Task<IActionResult> ResetPassword([FromBody] ResetPasswordRequestModel model)
        {
            if (!ModelState.IsValid)
            {
                return BadRequest(ModelState);
            }

            var user = await _userManager.FindByEmailAsync(model.Email);
            if (user == null)
            {
                return BadRequest(new { Message = "Invalid password reset request." });
            }

            string decodedToken;
            try
            {
                decodedToken = Encoding.UTF8.GetString(WebEncoders.Base64UrlDecode(model.Token));
            }
            catch (FormatException)
            {
                return BadRequest(new { Message = "This reset link is invalid or has expired." });
            }

            var result = await _userManager.ResetPasswordAsync(user, decodedToken, model.NewPassword);

            if (!result.Succeeded)
            {
                var errors = string.Join(", ", result.Errors.Select(e => e.Description));
                return BadRequest(new { Message = errors });
            }

            return Ok(new { Message = "Password has been successfully reset." });
        }

        /// <summary>Base URL of the React frontend from the "FrontendBaseUrl" setting, without a trailing slash.</summary>
        private string GetFrontendBaseUrl() =>
            (_configuration["FrontendBaseUrl"] ?? "https://words.realdevtips.com").TrimEnd('/');

        private async Task SendEmailRegistrationAsync(AbbAppUser user)
        {
            var code = await _userManager.GenerateEmailConfirmationTokenAsync(user);
            var encodedCode = WebEncoders.Base64UrlEncode(Encoding.UTF8.GetBytes(code));

            var emailConfirmationUrl =
                $"{GetFrontendBaseUrl()}/confirm-email?userId={Uri.EscapeDataString(user.Id)}&code={encodedCode}";

            var safeUrl = System.Net.WebUtility.HtmlEncode(emailConfirmationUrl);
            var body = BuildEmailBody(
                "Welcome to ABWords!",
                "Thanks for signing up. Please confirm your email address to activate your account.",
                "Confirm email",
                safeUrl,
                "This link expires in 4 hours. If you didn't create an account, you can ignore this email.");

            await _emailService.SendEmailAsync(user.Email!, "Confirm your ABWords account", body);
            await _userManager.SetAuthenticationTokenAsync(user, RefreshTokenProvider, ConfirmationSentAtName,
                DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture));
            _logger.LogInformation("Confirmation email sent to {Email}", user.Email);
        }

        /// <summary>
        /// When the user may request the next confirmation email, or null if they may request it now.
        /// </summary>
        private async Task<DateTime?> GetNextConfirmationResendAtAsync(AbbAppUser user)
        {
            var sentAtRaw = await _userManager.GetAuthenticationTokenAsync(user, RefreshTokenProvider, ConfirmationSentAtName);
            if (!DateTime.TryParse(sentAtRaw, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var sentAt))
            {
                return null;
            }

            var nextAt = sentAt.ToUniversalTime().Add(ConfirmationResendInterval);
            return nextAt > DateTime.UtcNow ? nextAt : null;
        }

        /// <summary>
        /// Keeps the UnconfirmedEmail role in step with <see cref="IdentityUser.EmailConfirmed"/>:
        /// unconfirmed users get UnconfirmedEmail instead of Guest; confirmed users lose it and get Guest
        /// if they have no other role. Also fixes users who registered before the role existed.
        /// </summary>
        private async Task SyncEmailConfirmationRoleAsync(AbbAppUser user)
        {
            var unconfirmedRole = UserRoles.UnconfirmedEmail.ToString();
            var guestRole = UserRoles.Guest.ToString();
            var roles = await _userManager.GetRolesAsync(user);

            if (!user.EmailConfirmed)
            {
                if (!roles.Contains(unconfirmedRole))
                {
                    await _userManager.AddToRoleAsync(user, unconfirmedRole);
                }
                if (roles.Contains(guestRole))
                {
                    await _userManager.RemoveFromRoleAsync(user, guestRole);
                }
                return;
            }

            if (roles.Contains(unconfirmedRole))
            {
                await _userManager.RemoveFromRoleAsync(user, unconfirmedRole);
                if (roles.Count == 1)
                {
                    await _userManager.AddToRoleAsync(user, guestRole);
                }
            }
        }

        /// <summary>Builds a simple HTML email with a call-to-action button. <paramref name="safeUrl"/> must already be HTML-encoded.</summary>
        private static string BuildEmailBody(string heading, string intro, string buttonText, string safeUrl, string footer) => $@"
<div style=""font-family:Arial,Helvetica,sans-serif;font-size:15px;color:#222;max-width:560px"">
  <h2 style=""margin:0 0 16px"">{heading}</h2>
  <p>{intro}</p>
  <p style=""margin:24px 0"">
    <a href=""{safeUrl}"" style=""background:#2563eb;color:#fff;padding:12px 20px;border-radius:6px;text-decoration:none;display:inline-block"">{buttonText}</a>
  </p>
  <p>If the button doesn't work, copy and paste this link into your browser:</p>
  <p style=""word-break:break-all""><a href=""{safeUrl}"">{safeUrl}</a></p>
  <p style=""color:#666;font-size:13px"">{footer}</p>
</div>";

        /// <summary>
        /// Brings the email role up to date and creates a new access/refresh token pair for a signed-in user.
        /// </summary>
        private async Task<AuthenticationResponse> IssueTokensAsync(AbbAppUser user)
        {
            await SyncEmailConfirmationRoleAsync(user);
            var userRoles = await _userManager.GetRolesAsync(user);

            var refreshToken = _tokenManager.GenerateRefreshToken();
            // The Name claim must be the UserName: controllers look the user up with FindByNameAsync(User.Identity.Name)
            var accessToken = _tokenManager.GenerateAccessToken(user.UserName ?? user.Email ?? string.Empty, userRoles);

            // Upsert: one refresh token row per user (PK = UserId + LoginProvider + Name)
            await _userManager.SetAuthenticationTokenAsync(user, RefreshTokenProvider, RefreshTokenName, refreshToken);
            await _userAccountService.RecordLoginAsync(user);

            return new AuthenticationResponse
            {
                User = new UserDto
                {
                    Email = user.Email ?? string.Empty,
                    UserName = user.UserName ?? string.Empty,
                    Id = new Guid(user.Id)
                },
                AccessToken = accessToken,
                RefreshToken = refreshToken
            };
        }

        /// <summary>
        /// Validates a Google ID token: Google's signature, expiry, issuer, and that it was issued for our
        /// client id (Google:ClientId). Returns null if the token is invalid or Google sign-in isn't configured.
        /// </summary>
        private async Task<GoogleJsonWebSignature.Payload?> ValidateGoogleIdTokenAsync(string idToken)
        {
            var clientId = _configuration["Google:ClientId"];
            if (string.IsNullOrEmpty(clientId))
            {
                _logger.LogError("Google sign-in is not configured: Google:ClientId is missing.");
                return null;
            }

            try
            {
                return await GoogleJsonWebSignature.ValidateAsync(idToken,
                    new GoogleJsonWebSignature.ValidationSettings { Audience = new[] { clientId } });
            }
            catch (InvalidJwtException ex)
            {
                _logger.LogWarning(ex, "Invalid Google ID token");
                return null;
            }
        }

        /// <summary>
        /// Signs in with a Google ID token from the "Sign in with Google" button. Creates the account on first
        /// sign-in, or links Google to an existing account with the same (Google-verified) email.
        /// </summary>
        [HttpPost]
        [AllowAnonymous]
        [Route("GoogleLogin")]
        public async Task<IActionResult> GoogleLogin([FromBody] GoogleLoginRequestModel model)
        {
            if (!ModelState.IsValid)
            {
                return BadRequest(ModelState);
            }

            var payload = await ValidateGoogleIdTokenAsync(model.IdToken);
            if (payload == null)
            {
                return Unauthorized(new { Message = "Google sign-in failed. Please try again." });
            }

            if (string.IsNullOrEmpty(payload.Email) || !payload.EmailVerified)
            {
                return Unauthorized(new { Message = "Your Google account has no verified email address." });
            }

            var loginInfo = new UserLoginInfo(GoogleProvider, payload.Subject, GoogleProvider);

            // 1. Already linked: Subject is Google's permanent user id
            var user = await _userManager.FindByLoginAsync(GoogleProvider, payload.Subject);

            if (user == null)
            {
                user = await _userManager.FindByEmailAsync(payload.Email);

                if (user != null)
                {
                    // 2. Existing account with this email: link Google to it
                    if (!user.EmailConfirmed)
                    {
                        // Whoever registered this email never proved they own it. Drop their password and
                        // session so they can't keep access to an account that now belongs to the Google owner.
                        if (await _userManager.HasPasswordAsync(user))
                        {
                            await _userManager.RemovePasswordAsync(user);
                        }
                        await _userManager.RemoveAuthenticationTokenAsync(user, RefreshTokenProvider, RefreshTokenName);
                        await _userManager.RemoveAuthenticationTokenAsync(user, RefreshTokenProvider, ConfirmationSentAtName);

                        user.EmailConfirmed = true;
                        await _userManager.UpdateAsync(user);
                    }

                    var linkResult = await _userManager.AddLoginAsync(user, loginInfo);
                    if (!linkResult.Succeeded)
                    {
                        _logger.LogError("Linking Google to {Email} failed: {Errors}",
                            user.Email, string.Join(", ", linkResult.Errors.Select(e => e.Description)));
                        return StatusCode(StatusCodes.Status500InternalServerError,
                            new { Message = "Google sign-in failed. Please try again later." });
                    }
                    _logger.LogInformation("Google account linked to {Email}", user.Email);
                }
                else
                {
                    // 3. New user: account without a password, email already verified by Google
                    user = new AbbAppUser
                    {
                        UserName = payload.Email,
                        Email = payload.Email,
                        EmailConfirmed = true,
                        FirstName = payload.GivenName,
                        LastName = payload.FamilyName,
                        RegDate = DateTime.UtcNow
                    };

                    var createResult = await _userManager.CreateAsync(user);
                    if (createResult.Succeeded)
                    {
                        createResult = await _userManager.AddToRoleAsync(user, UserRoles.Guest.ToString());
                    }
                    if (createResult.Succeeded)
                    {
                        createResult = await _userManager.AddLoginAsync(user, loginInfo);
                    }
                    if (!createResult.Succeeded)
                    {
                        _logger.LogError("Creating Google user {Email} failed: {Errors}",
                            payload.Email, string.Join(", ", createResult.Errors.Select(e => e.Description)));
                        if (user.Id != null && await _userManager.FindByIdAsync(user.Id) != null)
                        {
                            await _userManager.DeleteAsync(user);
                        }
                        return StatusCode(StatusCodes.Status500InternalServerError,
                            new { Message = "Could not create your account. Please try again later." });
                    }
                    _logger.LogInformation("User {Email} registered with Google", user.Email);
                }
            }

            if (UserAccountService.IsBlocked(user))
            {
                _logger.LogInformation("Blocked user {Email} tried to sign in with Google.", user.Email);
                return StatusCode(StatusCodes.Status403Forbidden, new { Message = BlockedMessage });
            }

            return Ok(await IssueTokensAsync(user));
        }

        [HttpPost]
        [Route("Login")]
        [AllowAnonymous]
        public async Task<IActionResult> Login([FromBody] LoginRequestModel model)
        {
            if (ModelState.IsValid)
            {
                var result = await _signInManager.PasswordSignInAsync(model.Email, model.Password,
                    model.RememberMe, lockoutOnFailure: false);

                _logger.LogInformation("Login attempt for {Email}", model.Email);

                var user = await _userManager.FindByNameAsync(model.Email);
                if (user == null) return Unauthorized(new { message = "Access denied. Please provide valid credentials" });

                // Lockout is reported before the password is checked: only say "blocked" to someone who knows the password
                if (result.IsLockedOut && await _userManager.CheckPasswordAsync(user, model.Password))
                {
                    _logger.LogInformation("Blocked user {Email} tried to log in.", model.Email);
                    return StatusCode(StatusCodes.Status403Forbidden, new { message = BlockedMessage });
                }

                if (result.Succeeded)
                {
                    return Ok(await IssueTokensAsync(user));
                }
                else
                {
                    return Unauthorized(new { message = "Access denied. Please provide valid credentials" });
                }
            }
            return BadRequest(ModelState);
        }

        [HttpPost]
        [Route("refresh")]
        public async Task<IActionResult> Refresh([FromBody] AuthenticationResponse tokenApiModel)
        {
            if (tokenApiModel is null)
                return BadRequest("Invalid client request");

            string? accessToken = tokenApiModel.AccessToken;
            string? refreshToken = tokenApiModel.RefreshToken;
            if (string.IsNullOrEmpty(accessToken) || string.IsNullOrEmpty(refreshToken))
                return BadRequest("Invalid client request");

            // The access token may be expired, but its signature must be ours
            ClaimsPrincipal principal;
            try
            {
                principal = _tokenManager.GetPrincipalFromExpiredToken(accessToken);
            }
            catch (Exception ex) when (ex is SecurityTokenException or ArgumentException)
            {
                return BadRequest("Invalid client request");
            }

            // Our tokens carry the user name in the Name claim (there is no NameIdentifier claim)
            var user = await _userManager.FindByNameAsync(principal.Identity?.Name ?? string.Empty);
            if (user is null)
                return BadRequest("Invalid client request");

            // The refresh token must be the one issued last to this user; it is single-use (rotated below)
            var storedRefreshToken = await _userManager.GetAuthenticationTokenAsync(user, RefreshTokenProvider, RefreshTokenName);
            if (string.IsNullOrEmpty(storedRefreshToken) ||
                !CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(storedRefreshToken), Encoding.UTF8.GetBytes(refreshToken)))
            {
                _logger.LogWarning("Refresh with an unknown refresh token for {Email}", user.Email);
                return Unauthorized(new { Message = "Your session has expired. Please log in again." });
            }

            if (UserAccountService.IsBlocked(user))
                return StatusCode(StatusCodes.Status403Forbidden, new { Message = BlockedMessage });

            await SyncEmailConfirmationRoleAsync(user);
            var roles = await _userManager.GetRolesAsync(user);

            var newAccessToken = _tokenManager.GenerateAccessToken(user.UserName ?? user.Email ?? string.Empty, roles);
            var newRefreshToken = _tokenManager.GenerateRefreshToken();

            // Upsert: one refresh token row per user (PK = UserId + LoginProvider + Name)
            await _userManager.SetAuthenticationTokenAsync(user, RefreshTokenProvider, RefreshTokenName, newRefreshToken);

            return Ok(new AuthenticationResponse()
            {
                AccessToken = newAccessToken,
                RefreshToken = newRefreshToken
            });
        }

        [HttpGet("exit")]
        public string ExitToken()
        {
            var signingKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(_options.SecretKey));

            var jwt = new JwtSecurityToken(
                issuer: _options.Issuer,
                audience: _options.Audience,
                claims: null,
                expires: DateTime.UtcNow.Add(TimeSpan.FromSeconds(1)),
                notBefore: DateTime.UtcNow,
                signingCredentials: new SigningCredentials(signingKey, SecurityAlgorithms.HmacSha256)
            );

            return new JwtSecurityTokenHandler().WriteToken(jwt);
        }
    }
}