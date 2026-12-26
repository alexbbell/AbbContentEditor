using AbbContentEditor.Controllers;
using AbbContentEditor.Data;
using AbbContentEditor.Helpers;
using AbbContentEditor.Models;
using AbbContentEditor.Models.Account;
using AbbContentEditor.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Moq;

namespace AbbContentEditor.Tests
{
    public class Tests
    {

        private readonly AccountController _controller;
        private readonly Mock<IOptions<JWTSettings>> _jwtOptions;
        private readonly Mock<UserManager<AbbAppUser>> _userManager;
        private readonly Mock<SignInManager<AbbAppUser>> _signInManager;
        private readonly Mock<ILogger<AccountController>> _logger;
        private readonly Mock<ITokenManager> _tokenManager;
        private readonly Mock<AbbAppContext> _context;


        public Tests()
        {

            var options = new DbContextOptionsBuilder<AbbAppContext>()
                .UseInMemoryDatabase(databaseName: "TestDb")
                .Options;
            _context = new Mock<AbbAppContext>(options);

            var userStore = new Mock<IUserStore<AbbAppUser>>();
            _userManager = new Mock<UserManager<AbbAppUser>>(userStore.Object, null!, null!, null!, null!, null!, null!, null!, null!);

            _signInManager = new Mock<SignInManager<AbbAppUser>>(
                _userManager.Object,
                new Mock<IHttpContextAccessor>().Object,
                new Mock<IUserClaimsPrincipalFactory<AbbAppUser>>().Object,
                null!, null!, null!, null!);

            _jwtOptions = new Mock<IOptions<JWTSettings>>();
            _logger = new Mock<ILogger<AccountController>>();
            _tokenManager = new Mock<ITokenManager>();

            // Create controller with all dependencies
            _controller = new AccountController(
                _jwtOptions.Object,
                _userManager.Object,
                _signInManager.Object,
                _logger.Object,
                _tokenManager.Object,
                _context.Object,
                null!, // ITurnstileService: not used by Login
                new UserAccountService(_userManager.Object, _context.Object),
                null!, // IEmailService: not used by Login
                null!  // IConfiguration: not used by Login
            );

        }
        [SetUp]
        public void Setup()
        {

        }

        [Test]
        public async Task Login_WithValidCredentials_ReturnsToken()
        {
            // Arrange
            var model = new LoginRequestModel
            {
                Email = "test@example.com",
                Password = "P@ssw0rd",
                RememberMe = false
            };

            // The response converts the id to a Guid
            var user = new AbbAppUser { Id = Guid.NewGuid().ToString(), Email = model.Email, UserName = model.Email, EmailConfirmed = true };

            _signInManager.Setup(m => m.PasswordSignInAsync(model.Email, model.Password, model.RememberMe, false))
                .ReturnsAsync(Microsoft.AspNetCore.Identity.SignInResult.Success);

            _userManager.Setup(m => m.FindByNameAsync(model.Email)).ReturnsAsync(user);
            _userManager.Setup(m => m.GetRolesAsync(user)).ReturnsAsync(new List<string> { "Admin" });

            _tokenManager.Setup(m => m.GenerateAccessToken(model.Email, It.IsAny<IList<string>>()))
                .Returns("access_token");

            _tokenManager.Setup(m => m.GenerateRefreshToken()).Returns("refresh_token");

            // Refresh token and last-login time are stored through UserManager
            _userManager.Setup(m => m.SetAuthenticationTokenAsync(user, It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>()))
                .ReturnsAsync(IdentityResult.Success);

            // Act
            var result = await _controller.Login(model);

            // Assert
            Assert.That(result, Is.InstanceOf<OkObjectResult>());
            var okResult = (OkObjectResult)result;

            Assert.That(okResult.Value, Is.TypeOf<AuthenticationResponse>());
            var response = (AuthenticationResponse)okResult.Value!;

            Assert.That(response.AccessToken, Is.EqualTo("access_token"));
            Assert.That(response.RefreshToken, Is.EqualTo("refresh_token"));
            Assert.That(response.User.Email, Is.EqualTo(model.Email));
            _userManager.Verify(m => m.SetAuthenticationTokenAsync(user, It.IsAny<string>(), It.IsAny<string>(), "refresh_token"), Times.Once);
        }






    }
}
