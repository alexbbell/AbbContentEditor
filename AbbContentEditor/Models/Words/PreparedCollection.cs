using System.ComponentModel.DataAnnotations;

namespace AbbContentEditor.Models.Words
{
    /// <summary>
    /// Word collection prepared by administrators. Users don't learn it directly:
    /// they copy its words into their own <see cref="WordCollection"/>.
    /// </summary>
    public class PreparedCollection : BaseClass
    {
        /// <summary>CEFR level, one of <see cref="Levels"/>.</summary>
        public string Level { get; set; } = string.Empty;

        /// <summary>ISO 639 code of the language being learned (Translate1).</summary>
        public string WordLanguage { get; set; } = string.Empty;

        /// <summary>ISO 639 code of the translation language (Translate2).</summary>
        public string TranslationLanguage { get; set; } = string.Empty;

        /// <summary>Stored as a jsonb column.</summary>
        public List<Word> Words { get; set; } = [];

        public static readonly string[] Levels = ["A1", "A2", "B1", "B2", "C1", "C2"];
    }

    // ---------- Request DTOs ----------

    public class SavePreparedCollectionDto : IValidatableObject
    {
        [Required, MaxLength(200)]
        public string Title { get; set; } = string.Empty;

        [Required]
        public string Level { get; set; } = string.Empty;

        [Required, RegularExpression("^[a-z]{2,3}$", ErrorMessage = "The word language must be a language code, e.g. \"en\".")]
        public string WordLanguage { get; set; } = string.Empty;

        [Required, RegularExpression("^[a-z]{2,3}$", ErrorMessage = "The translation language must be a language code, e.g. \"en\".")]
        public string TranslationLanguage { get; set; } = string.Empty;

        [Required]
        public List<Word> Words { get; set; } = [];

        public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
        {
            if (!PreparedCollection.Levels.Contains(Level))
                yield return new ValidationResult($"The level must be one of: {string.Join(", ", PreparedCollection.Levels)}.", [nameof(Level)]);

            if (WordLanguage == TranslationLanguage)
                yield return new ValidationResult("The word and translation languages must be different.", [nameof(TranslationLanguage)]);

            if (!Words.Any(w => !string.IsNullOrWhiteSpace(w?.Translate1) && !string.IsNullOrWhiteSpace(w.Translate2)))
                yield return new ValidationResult("Add at least one word with its translation.", [nameof(Words)]);
        }
    }

    public class AddPreparedWordsDto
    {
        /// <summary>Words to copy; null means all words of the prepared collection.</summary>
        public List<Guid>? WordIds { get; set; }

        /// <summary>The user's own collection to add the words to; null creates a new one.</summary>
        public int? TargetCollectionId { get; set; }
    }

    // ---------- Response DTOs ----------

    public class PreparedCollectionListItemDto
    {
        public int Id { get; set; }
        public string Title { get; set; } = string.Empty;
        public string Level { get; set; } = string.Empty;
        public string WordLanguage { get; set; } = string.Empty;
        public string TranslationLanguage { get; set; } = string.Empty;
        public int WordCount { get; set; }
        public DateTime UpdDate { get; set; }
    }

    public class PreparedCollectionDto : PreparedCollectionListItemDto
    {
        public List<Word> Words { get; set; } = [];
    }

    public class AddPreparedWordsResultDto
    {
        public int CollectionId { get; set; }
        public string CollectionTitle { get; set; } = string.Empty;
        public int Added { get; set; }
        /// <summary>Words the target collection already had.</summary>
        public int Skipped { get; set; }
    }
}
