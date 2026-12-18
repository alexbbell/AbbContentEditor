using AbbContentEditor.Helpers;
using AbbContentEditor.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using System.Net;

namespace AbbContentEditor.Controllers
{
    /// <summary>
    /// Diagnostics for outgoing mail. Admin-only so it can't be used as an open relay.
    /// </summary>
    [Route("api/[controller]")]
    [ApiController]
    [Authorize(Roles = "Admin")]
    public class EmailController : ControllerBase
    {
        private readonly IEmailService _emailService;
        private readonly UserManager<AbbAppUser> _userManager;
        private readonly SmtpSettings _smtp;
        private readonly ILogger<EmailController> _logger;

        public EmailController(IEmailService emailService, UserManager<AbbAppUser> userManager,
            IOptions<SmtpSettings> smtp, ILogger<EmailController> logger)
        {
            _emailService = emailService;
            _userManager = userManager;
            _smtp = smtp.Value;
            _logger = logger;
        }

        /// <summary>
        /// Sends a test email. Goes to the logged-in admin's own address unless <paramref name="to"/> is given.
        /// </summary>
        /// <param name="to">Optional recipient override.</param>
        // POST: api/Email/test
        [HttpPost("test")]
        public async Task<IActionResult> SendTest([FromQuery] string? to, CancellationToken cancellationToken)
        {
            var recipient = to;
            if (string.IsNullOrWhiteSpace(recipient))
            {
                var user = await _userManager.FindByNameAsync(User.Identity?.Name ?? string.Empty);
                recipient = user?.Email;
            }
            if (string.IsNullOrWhiteSpace(recipient))
                return BadRequest("No recipient: pass ?to=<address> or set an email on your account.");

            var sentAt = DateTime.UtcNow;
            var body = $"""
                <h2>ABWords test email</h2>
                <p>If you can read this, outgoing mail from the API works.</p>
                <ul>
                  <li>Sent at (UTC): {sentAt:yyyy-MM-dd HH:mm:ss}</li>
                  <li>SMTP: {WebUtility.HtmlEncode(_smtp.Host)}:{_smtp.Port} ({_smtp.Security})</li>
                  <li>From: {WebUtility.HtmlEncode(_smtp.FromEmail)}</li>
                </ul>
                """;

            try
            {
                await _emailService.SendEmailAsync(recipient, $"ABWords test email {sentAt:HH:mm:ss}", body, cancellationToken);
                return Ok(new { message = "Email sent.", to = recipient, sentAtUtc = sentAt });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Test email to {Recipient} failed", recipient);
                return StatusCode(StatusCodes.Status502BadGateway, new
                {
                    message = "Sending failed.",
                    to = recipient,
                    smtp = $"{_smtp.Host}:{_smtp.Port} ({_smtp.Security})",
                    error = ex.GetType().Name,
                    detail = ex.Message
                });
            }
        }
    }
}
