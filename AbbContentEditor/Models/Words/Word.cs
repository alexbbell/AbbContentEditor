using System.Text.Json;
using System.Text.Json.Serialization;

namespace AbbContentEditor.Models.Words
{
    public class Word
    {
        public Guid Id {  get; set; }
        public string Translate1 { get; set; } = string.Empty;
        public string Translate2 { get; set; } = string.Empty;
        public string? Translate3 { get; set; }
        /// <summary>The user marked the word as learned: the exercise no longer asks it.
        /// Null in an update request means "keep the stored value".</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public bool? Learned { get; set; }
    }

    public class SetWordLearnedDto
    {
        public bool Learned { get; set; } = true;
        /// <summary>Fallback match when the word has no id (old data).</summary>
        public string? Word { get; set; }
    }

    
    public class WordCollectionBase : BaseClass
    {
        private string? WordsCollectionString { get; set; }
        public AbbAppUser Author { get; set; } = null!;
    }

    public class WordCollection : WordCollectionBase
    {
        public JsonDocument? WordsCollection
        {
            get => WordsCollectionString is null ? null : JsonDocument.Parse(WordsCollectionString);
            set => WordsCollectionString = value?.RootElement.GetRawText();
        }
        private string? WordsCollectionString { get; set; }
        // public JsonDocument WordsCollection { get; set; }
        public new AbbAppUser Author { get; set; } = null!;
    }

    public class CreateWordCollectionDto
    {
        public string Title { get; set; } = string.Empty;
        public List<Word> Words { get; set; } = [];
    }

}
