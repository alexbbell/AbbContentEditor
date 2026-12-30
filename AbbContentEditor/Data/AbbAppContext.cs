using AbbContentEditor.Models;
using AbbContentEditor.Models.Words;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using System.Text.Json;

namespace AbbContentEditor.Data
{
    public class AbbAppContext : IdentityDbContext<AbbAppUser, AbbAppUserRole, string>
    {
        public virtual DbSet<Category> Categories { get; set; }
        public virtual DbSet<Blog> Blogs { get; set; }
        public virtual DbSet<BankOperation> BankOperations { get; set; }
        public virtual DbSet<Countdown> Countdowns { get; set; }
        public virtual DbSet<WordCollection> WordCollections { get; set; }
        public virtual DbSet<PreparedCollection> PreparedCollections { get; set; }
        public virtual DbSet<WordHistory> WordHistories { get; set; }
        public virtual DbSet<ExerciseSession> ExerciseSessions { get; set; }
        public virtual DbSet<SiteRequest> SiteRequests { get; set; }

        public AbbAppContext(DbContextOptions<AbbAppContext> options) : base(options) { }

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            base.OnModelCreating(modelBuilder);

            // Configure JSON column for PostgreSQL natively
            modelBuilder.Entity<WordCollection>(entity =>
            {
                entity.Property(e => e.WordsCollection)
                      .HasColumnType("jsonb");
            });

            modelBuilder.Entity<PreparedCollection>(entity =>
            {
                entity.Property(e => e.Title).HasMaxLength(200);
                entity.Property(e => e.Level).HasMaxLength(2);
                entity.Property(e => e.WordLanguage).HasMaxLength(3);
                entity.Property(e => e.TranslationLanguage).HasMaxLength(3);
                entity.Property(e => e.Words)
                      .HasColumnType("jsonb")
                      .HasConversion(
                          words => JsonSerializer.Serialize(words, JsonSerializerOptions.Web),
                          json => JsonSerializer.Deserialize<List<Word>>(json, JsonSerializerOptions.Web) ?? new List<Word>(),
                          // The list is always replaced as a whole, never changed in place
                          new ValueComparer<List<Word>>(
                              (a, b) => ReferenceEquals(a, b),
                              words => words.Count,
                              words => words));
            });

            modelBuilder.Entity<ExerciseSession>(entity =>
            {
                entity.HasOne(e => e.IdentityUser)
                      .WithMany()
                      .HasForeignKey(e => e.IdentityUserId)
                      .OnDelete(DeleteBehavior.Cascade);
                entity.HasMany(e => e.Answers)
                      .WithOne(a => a.ExerciseSession)
                      .HasForeignKey(a => a.ExerciseSessionId)
                      .OnDelete(DeleteBehavior.Cascade);
                entity.HasIndex(e => new { e.IdentityUserId, e.StartedAt });
            });

            // Override default AspNet Identity table names
            string prefix = "Abb_";
            modelBuilder.Entity<AbbAppUser>(entity => { entity.ToTable(name: $"{prefix}Users"); });
            modelBuilder.Entity<AbbAppUserRole>(entity => { entity.ToTable(name: $"{prefix}Roles"); });
            modelBuilder.Entity<IdentityUserRole<string>>(entity => { entity.ToTable($"{prefix}UserRoles"); });
            modelBuilder.Entity<IdentityUserClaim<string>>(entity => { entity.ToTable($"{prefix}UserClaims"); });
            modelBuilder.Entity<IdentityUserLogin<string>>(entity => { entity.ToTable($"{prefix}UserLogins"); });
            modelBuilder.Entity<IdentityUserToken<string>>(entity => { entity.ToTable($"{prefix}UserTokens"); });
            modelBuilder.Entity<IdentityRoleClaim<string>>(entity => { entity.ToTable($"{prefix}RoleClaims"); });

            // Static Seed Data
            modelBuilder.Entity<Category>().HasData(
                new Category { Id = 1, Name = "Lifestyle" },
                new Category { Id = 2, Name = "Sport" },
                new Category { Id = 3, Name = "Software Development" }
            );

            modelBuilder.Entity<Blog>().HasData(
                new Blog
                {
                    Id = 1,
                    ImageUrl = "imageUrl",
                    IsDeleted = false,
                    Title = "My first blog post from dbcontext migration",
                    CategoryId = 1,
                    Preview = "Vitafit Digital Personal Scales for People, Weighing Professional since 2001, Body Scales with Clear LED Display and Step-On, 180 kg, Batteries Included, Silver Black…",
                    TheText = "HIGH PRECISION GUARANTEE With more than 20 years experience in the scale industry, we have developed the scale with the best technology and expertise, guaranteeing high accuracy of 0.1lb/0.05kg throughout the life of the scale.\r\nEasy to use: the scale people uses up-to-date digital technology, along with many friendly functions, including: auto calibration, auto step up, auto power off, convenient large platform in 280 x 280 mm, 3 x AAA batteries included, 3 unit switch: lb/kg/st, and high precision in full weighing range."
                }
            );
        }
    }
}