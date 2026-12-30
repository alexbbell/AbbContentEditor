using AbbContentEditor.Data;
using AbbContentEditor.Models;
using AbbContentEditor.Models.Words;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System.Text.Json;

namespace AbbContentEditor.Controllers
{
    /// <summary>
    /// Prepared word collections: administrators manage them, every signed-in user can browse them
    /// and copy the words into their own collections.
    /// </summary>
    [Route("api/[controller]")]
    [ApiController]
    [Authorize]
    public class PreparedCollectionsController : ControllerBase
    {
        // Same JSON format as the user collections saved by WordController
        private static readonly JsonSerializerOptions WordsJson = new(JsonSerializerDefaults.Web);

        private readonly AbbAppContext _context;
        private readonly UserManager<AbbAppUser> _userManager;
        private readonly ILogger<PreparedCollectionsController> _logger;

        public PreparedCollectionsController(AbbAppContext context, UserManager<AbbAppUser> userManager,
            ILogger<PreparedCollectionsController> logger)
        {
            _context = context;
            _userManager = userManager;
            _logger = logger;
        }

        // GET: api/PreparedCollections
        [HttpGet]
        public async Task<ActionResult<List<PreparedCollectionListItemDto>>> GetAll()
        {
            var collections = await _context.PreparedCollections.AsNoTracking()
                .OrderBy(c => c.Level).ThenBy(c => c.Title)
                .ToListAsync();
            return Ok(collections.Select(c => c.ToListItemDto()).ToList());
        }

        // GET: api/PreparedCollections/5
        [HttpGet("{id:int}")]
        public async Task<ActionResult<PreparedCollectionDto>> Get(int id)
        {
            var collection = await _context.PreparedCollections.AsNoTracking().FirstOrDefaultAsync(c => c.Id == id);
            return collection == null ? CollectionNotFound() : Ok(collection.ToDto());
        }

        // POST: api/PreparedCollections
        [HttpPost]
        [Authorize(Roles = "Admin")]
        public async Task<ActionResult<PreparedCollectionDto>> Create([FromBody] SavePreparedCollectionDto request)
        {
            var collection = new PreparedCollection { PubDate = DateTime.UtcNow };
            Apply(collection, request);
            _context.PreparedCollections.Add(collection);
            await _context.SaveChangesAsync();

            _logger.LogInformation("Admin {Admin} created prepared collection {Id}", User.Identity?.Name, collection.Id);
            return CreatedAtAction(nameof(Get), new { id = collection.Id }, collection.ToDto());
        }

        // PUT: api/PreparedCollections/5
        [HttpPut("{id:int}")]
        [Authorize(Roles = "Admin")]
        public async Task<IActionResult> Update(int id, [FromBody] SavePreparedCollectionDto request)
        {
            var collection = await _context.PreparedCollections.FirstOrDefaultAsync(c => c.Id == id);
            if (collection == null) return CollectionNotFound();

            Apply(collection, request);
            await _context.SaveChangesAsync();

            _logger.LogInformation("Admin {Admin} updated prepared collection {Id}", User.Identity?.Name, id);
            return NoContent();
        }

        // DELETE: api/PreparedCollections/5     (words already copied by users are kept)
        [HttpDelete("{id:int}")]
        [Authorize(Roles = "Admin")]
        public async Task<IActionResult> Delete(int id)
        {
            var collection = await _context.PreparedCollections.FirstOrDefaultAsync(c => c.Id == id);
            if (collection == null) return CollectionNotFound();

            _context.PreparedCollections.Remove(collection);
            await _context.SaveChangesAsync();

            _logger.LogInformation("Admin {Admin} deleted prepared collection {Id}", User.Identity?.Name, id);
            return NoContent();
        }

        // POST: api/PreparedCollections/5/add   body: { "wordIds": [...], "targetCollectionId": 7 }
        [HttpPost("{id:int}/add")]
        public async Task<ActionResult<AddPreparedWordsResultDto>> AddWords(int id, [FromBody] AddPreparedWordsDto request)
        {
            var user = await _userManager.FindByNameAsync(User.GetUsername()!);
            if (user == null) return BadRequest(new { Message = "User not found." });

            var prepared = await _context.PreparedCollections.AsNoTracking().FirstOrDefaultAsync(c => c.Id == id);
            if (prepared == null) return CollectionNotFound();

            var selected = prepared.Words;
            if (request.WordIds != null)
            {
                var ids = request.WordIds.ToHashSet();
                selected = selected.Where(w => ids.Contains(w.Id)).ToList();
            }
            if (selected.Count == 0) return BadRequest(new { Message = "Select at least one word." });

            WordCollection target;
            if (request.TargetCollectionId is int targetId)
            {
                var existing = await _context.WordCollections
                    .FirstOrDefaultAsync(c => c.Id == targetId && c.Author.Id == user.Id);
                if (existing == null) return NotFound(new { Message = "Your collection was not found." });
                target = existing;
            }
            else
            {
                target = new WordCollection { Author = user, Title = prepared.Title, PubDate = DateTime.UtcNow };
                _context.WordCollections.Add(target);
            }

            var words = target.WordsCollection?.Deserialize<List<Word>>(WordsJson) ?? [];
            var known = words.Select(WordKey).ToHashSet();
            var added = 0;
            foreach (var word in selected)
            {
                if (!known.Add(WordKey(word))) continue;
                words.Add(new Word
                {
                    Id = Guid.NewGuid(),
                    Translate1 = word.Translate1,
                    Translate2 = word.Translate2,
                    Translate3 = word.Translate3,
                });
                added++;
            }

            if (added > 0)
            {
                target.WordsCollection = JsonSerializer.SerializeToDocument(words, WordsJson);
                target.UpdDate = DateTime.UtcNow;
                await _context.SaveChangesAsync();
            }

            return Ok(new AddPreparedWordsResultDto
            {
                CollectionId = target.Id,
                CollectionTitle = target.Title,
                Added = added,
                Skipped = selected.Count - added,
            });
        }

        private static (string, string) WordKey(Word word) =>
            ((word.Translate1 ?? string.Empty).Trim().ToLowerInvariant(), (word.Translate2 ?? string.Empty).Trim().ToLowerInvariant());

        private static void Apply(PreparedCollection collection, SavePreparedCollectionDto request)
        {
            collection.Title = request.Title.Trim();
            collection.Level = request.Level;
            collection.WordLanguage = request.WordLanguage;
            collection.TranslationLanguage = request.TranslationLanguage;
            collection.UpdDate = DateTime.UtcNow;

            // Users select words by id, so every word needs a unique one
            var usedIds = new HashSet<Guid> { Guid.Empty };
            collection.Words = request.Words
                .Where(w => !string.IsNullOrWhiteSpace(w?.Translate1) && !string.IsNullOrWhiteSpace(w.Translate2))
                .Select(w => new Word
                {
                    Id = usedIds.Add(w.Id) ? w.Id : Guid.NewGuid(),
                    Translate1 = w.Translate1.Trim(),
                    Translate2 = w.Translate2.Trim(),
                    Translate3 = string.IsNullOrWhiteSpace(w.Translate3) ? null : w.Translate3.Trim(),
                })
                .ToList();
        }

        private NotFoundObjectResult CollectionNotFound() => NotFound(new { Message = "Prepared collection not found." });
    }
}
