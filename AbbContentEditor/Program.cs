using AbbContentEditor;
using AbbContentEditor.Data;
using AbbContentEditor.Data.Repositories;
using AbbContentEditor.Data.UoW;
using AbbContentEditor.Helpers;
using AbbContentEditor.Middleware;
using AbbContentEditor.Models;
using AbbContentEditor.Services;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using NLog;
using NLog.Web;
using System.Text;
using System.Threading.RateLimiting;


var logger = NLog.LogManager.Setup().LoadConfigurationFromAppSettings().GetCurrentClassLogger();
logger.Debug("init main");



try
{
    var builder = WebApplication.CreateBuilder(args);

    // Add services to the container.

    builder.Services.AddControllers();
    // Learn more about configuring Swagger/OpenAPI at https://aka.ms/aspnetcore/swashbuckle
    builder.Services.AddEndpointsApiExplorer();
    builder.Services.AddSwaggerGen();



    // NLog: Setup NLog for Dependency injection
    builder.Logging.ClearProviders();
    builder.Logging.SetMinimumLevel(Microsoft.Extensions.Logging.LogLevel.Trace);
    builder.Host.UseNLog();

    string? connStr = builder.Configuration.GetConnectionString("PGSQLConnectionString");
    //string connStr = builder.Configuration.GetConnectionString("SQLiteConnectionString"); 
    //// options.UseSqlite(connStr);

    builder.Services.AddDbContext<AbbAppContext>(options =>
    {
        /// // options.UseSqlite(connStr);
         
         options.UseNpgsql(connStr);
         options.LogTo(Console.WriteLine, Microsoft.Extensions.Logging.LogLevel.Error)
        .EnableSensitiveDataLogging().
        ConfigureWarnings(warnings =>
               warnings.Ignore(Microsoft.EntityFrameworkCore.Diagnostics.RelationalEventId.PendingModelChangesWarning));
        //options.UseNpgsql(connStr, npgsqlOptions =>
        //{
        //    npgsqlOptions.EnableRetryOnFailure(
        //        maxRetryCount: 5,
        //        maxRetryDelay: TimeSpan.FromSeconds(10),
        //        errorCodesToAdd: null
        //        );
        //});
    });
    
    builder.Services.AddScoped<AbbFileRepository>();

    IHostEnvironment env = builder.Environment;
    builder.Configuration
    .SetBasePath(env.ContentRootPath)
    .AddJsonFile("appsettings.json", optional: true, reloadOnChange: true)
    .AddJsonFile($"appsettings.{env.EnvironmentName}.json", optional: true, reloadOnChange: true)
    .AddEnvironmentVariables();

    var MyAllowSpecificOrigins = "_myAllowSpecificOrigins";

    Console.WriteLine(env.IsDevelopment());
    var corsOrigins = builder.Configuration.GetSection("CorsOrigins")
                .Get<string[]>() ?? Array.Empty<string>();
      


    builder.Services.AddCors(options =>
    {
        options.AddPolicy(name: MyAllowSpecificOrigins,
            policy =>
            {
                policy
                .WithOrigins(corsOrigins)
                .AllowAnyMethod()
                .AllowAnyHeader()
                .AllowCredentials();
            });
    });




    builder.Services.Configure<JWTSettings>(builder.Configuration.GetSection("JWTSettings"));
    var secretKey = builder.Configuration.GetSection("JWTSettings:SecretKey").Value
        ?? throw new InvalidOperationException("JWTSettings:SecretKey is not configured");
    var issuer = builder.Configuration.GetSection("JWTSettings:Issuer").Value;
    var audience = builder.Configuration.GetSection("JWTSettings:Audience").Value;
    var signingKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(secretKey));

    builder.Services.Configure<IdentityOptions >(options =>
    {
        options.Password.RequireDigit = true;
        // Lockout settings.
        options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(5);
        options.Lockout.MaxFailedAccessAttempts = 5;
        options.Lockout.AllowedForNewUsers = true;

        // User settings.
        options.User.AllowedUserNameCharacters =
        "abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789-._@+";
        options.User.RequireUniqueEmail = false;
        options.Tokens.ProviderMap.Add("CustomEmailConfirmation",
        new TokenProviderDescriptor(
            typeof(CustomEmailConfirmationTokenProvider<AbbAppUser>)));
        options.Tokens.EmailConfirmationTokenProvider = "CustomEmailConfirmation";

    });
    builder.Services.AddTransient<CustomEmailConfirmationTokenProvider<AbbAppUser>>();

    builder.Services.AddRateLimiter(options =>
    {
        options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
        options.OnRejected = (ctx, _) =>
        {
            var logger = ctx.HttpContext.RequestServices.GetRequiredService<ILoggerFactory>()
                          .CreateLogger("RateLimiter");
            logger.LogWarning("429 for {IP} on {Path}",
                ctx.HttpContext.Connection.RemoteIpAddress?.ToString(),
                ctx.HttpContext.Request.Path);
            return ValueTask.CompletedTask;
        };

        options.AddPolicy("contact-limit", http =>
            RateLimitPartition.GetFixedWindowLimiter(
                http.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = 5,                 // super low for testing
                    Window = TimeSpan.FromSeconds(30),
                    QueueLimit = 1,                  // no queue -> instant 429
                    AutoReplenishment = true
                }));
    });

    //builder.Services.AddTransient<IConfiguration>( sp =>
    //{
    //    IConfigurationBuilder configurationBuilder = new ConfigurationBuilder();
    //    // configurationBuilder.AddJsonFile("appsettings.json", optional: true, reloadOnChange: true);
    //    configurationBuilder.AddJsonFile($"appsettings.{env.EnvironmentName}.json", true, true);
    //    return configurationBuilder.Build();
    //});

    Console.WriteLine(DateTime.Now);
    builder.Services.AddScoped<AbbAppContext>().
            AddTransient<ITokenManager, TokenManager>();

    builder.Services.AddScoped(typeof(IRepository<>), typeof(Repository<>));
    builder.Services.AddScoped<ImageUtilities>();

    //.AddHttpContextAccessor()
    builder.Services.AddScoped<IUnitOfWork, UnitOfWork>();


    builder.Services.AddHttpClient<ITurnstileService, TurnstileService>();

    builder.Services.Configure<SmtpSettings>(builder.Configuration.GetSection("Smtp"));
    builder.Services.AddTransient<IEmailService, EmailKitSender>();

    builder.Services.AddIdentity<AbbAppUser, AbbAppUserRole>(options =>
    {
        options.User.RequireUniqueEmail = true;
        // Users with an unconfirmed email can log in; they get the UnconfirmedEmail role until they confirm.
        options.SignIn.RequireConfirmedAccount = false;
        options.SignIn.RequireConfirmedEmail = false;
        options.SignIn.RequireConfirmedPhoneNumber = false;
    })
    .AddRoles<AbbAppUserRole>()
    .AddEntityFrameworkStores<AbbAppContext>()
    .AddDefaultTokenProviders();

    builder.Services.AddScoped<CreateDefaultData>();
    builder.Services.AddScoped<UserAccountService>();

    builder.Services.AddAuthorization(options =>
    {
        options.AddPolicy("AdminsOnly", policy => policy.RequireRole("Admins"));
    });

    builder.Services.AddAuthentication(options =>
    {
        options.DefaultAuthenticateScheme = JwtBearerDefaults.AuthenticationScheme;
        options.DefaultChallengeScheme = JwtBearerDefaults.AuthenticationScheme;
        options.DefaultScheme = JwtBearerDefaults.AuthenticationScheme;

    })
    .AddJwtBearer(options =>
    {
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = issuer,
            ValidateAudience = true,
            ValidAudience = audience,
            ValidateLifetime = true,
            IssuerSigningKey = signingKey,
            ValidateIssuerSigningKey = true,
            ClockSkew = TimeSpan.Zero // Optional: Set clock skew to zero for testing purposes
        };

        // Access tokens live for hours: reject them at once when the user is blocked or deleted
        options.Events = new JwtBearerEvents
        {
            OnTokenValidated = async context =>
            {
                var userName = context.Principal?.Identity?.Name;
                if (string.IsNullOrEmpty(userName))
                {
                    context.Fail("Token has no user name.");
                    return;
                }

                var db = context.HttpContext.RequestServices.GetRequiredService<AbbAppContext>();
                var normalized = userName.ToUpperInvariant();
                var account = await db.Users.AsNoTracking()
                    .Where(u => u.NormalizedUserName == normalized)
                    .Select(u => new { u.LockoutEnd })
                    .FirstOrDefaultAsync();

                if (account == null)
                {
                    context.Fail("User no longer exists.");
                }
                else if (account.LockoutEnd.HasValue && account.LockoutEnd.Value > DateTimeOffset.UtcNow)
                {
                    context.Fail("User is blocked.");
                }
            }
        };
    });

    builder.Services.AddAuthorization(options =>
    {
        options.AddPolicy("AdminsOnly", policy => policy.RequireRole("Admins"));
        options.AddPolicy("Guest", policy => policy.RequireRole("Guest"));
    });

    // Configure AddOpenApi to output OpenAPI 3.0 instead of 3.1
    builder.Services.AddOpenApi(options =>
    {
        options.OpenApiVersion = Microsoft.OpenApi.OpenApiSpecVersion.OpenApi3_0;
    });
    var app = builder.Build();

    //app.UseMiddleware<TokenExpirationMiddleware>();
    app.UseMiddleware<RequestLoggingMiddleware>();

    app.UseCors(MyAllowSpecificOrigins);
    app.UseRouting();


    
    Console.WriteLine("Dev or not");
    Console.WriteLine(app.Environment.IsDevelopment());
    // Configure the HTTP request pipeline.
    if (app.Environment.IsDevelopment())
    {
        app.UseSwagger();
        app.MapOpenApi();
        app.UseSwaggerUI(c =>
        {
            // Change /openapi/v1.json to /swagger/v1/swagger.json
            c.SwaggerEndpoint("/openapi/v1.json", "API v1");
        });
    }

    app.UseHttpsRedirection();
    app.UseAuthentication();
    app.UseAuthorization();

    app.UseRateLimiter();

    app.MapControllers();


    //var context = app.Services.GetService<AbbAppContext>();
    
    using (var scope = app.Services.CreateScope())
    {
        Console.WriteLine("Try create user");

        var scopedProvider = scope.ServiceProvider;
        var userManager = scopedProvider.GetRequiredService<UserManager<AbbAppUser>>();
        var userStore = scopedProvider.GetRequiredService<IUserStore<AbbAppUser>>();
        
        var roleManager = scopedProvider.GetRequiredService<RoleManager<AbbAppUserRole>>();
        CreateDefaultData createDefaultData = new CreateDefaultData(userManager, userStore, roleManager);
        await createDefaultData.InitializeAsync();
        }

        app.Run();
}
catch (Exception exception)
{
    // NLog: catch setup errors
    logger.Error(exception, "Stopped program because of exception");
    throw;
}
finally
{

    // Ensure to flush and stop internal timers/threads before application-exit (Avoid segmentation fault on Linux)
    NLog.LogManager.Shutdown();
}
