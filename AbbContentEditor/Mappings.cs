using AbbContentEditor.Models;
using AbbContentEditor.Models.Words;

namespace AbbContentEditor
{
    /// <summary>
    /// Hand-written entity &lt;-&gt; DTO mappings (replaces AutoMapper).
    /// </summary>
    public static class Mappings
    {
        public static BlogListItem ToListItem(this Blog src) => new()
        {
            Id = src.Id,
            Title = src.Title,
            PubDate = src.PubDate,
            UpdDate = src.UpdDate,
            Preview = src.Preview,
            ImageUrl = src.ImageUrl,
            CategoryId = src.CategoryId,
            CategoryName = src.Category?.Name,
            IsDeleted = src.IsDeleted,
        };

        public static BlogListItemUser ToListItemUser(this Blog src) => new()
        {
            Id = src.Id,
            Title = src.Title,
            PubDate = src.PubDate,
            UpdDate = src.UpdDate,
            Preview = src.Preview,
            ImageUrl = src.ImageUrl,
            CategoryId = src.CategoryId,
            CategoryName = src.Category?.Name,
            IsDeleted = src.IsDeleted,
            TheText = src.TheText,
        };

        public static WordHistoryDto ToDto(this WordHistory src) => new()
        {
            Id = src.Id,
            Word = src.Word,
            Correct = src.Correct,
            AnswerTime = src.AnswerTime,
        };

        public static WordHistory ToEntity(this WordHistoryDto src) => new()
        {
            Id = src.Id,
            Word = src.Word!,
            Correct = src.Correct,
            AnswerTime = src.AnswerTime,
        };

        public static UserDto ToDto(this AbbAppUser src) => new()
        {
            Id = Guid.TryParse(src.Id, out var id) ? id : Guid.Empty,
            UserName = src.UserName!,
            Email = src.Email!,
            TwoFactorEnabled = src.TwoFactorEnabled,
        };

        public static PreparedCollectionListItemDto ToListItemDto(this PreparedCollection src) => new()
        {
            Id = src.Id,
            Title = src.Title,
            Level = src.Level,
            WordLanguage = src.WordLanguage,
            TranslationLanguage = src.TranslationLanguage,
            WordCount = src.Words.Count,
            UpdDate = src.UpdDate,
        };

        public static PreparedCollectionDto ToDto(this PreparedCollection src) => new()
        {
            Id = src.Id,
            Title = src.Title,
            Level = src.Level,
            WordLanguage = src.WordLanguage,
            TranslationLanguage = src.TranslationLanguage,
            WordCount = src.Words.Count,
            UpdDate = src.UpdDate,
            Words = src.Words,
        };

        public static ExerciseSessionDto ToDto(this ExerciseSession src) => new()
        {
            Id = src.Id,
            CollectionId = src.WordCollectionId,
            StartedAt = src.StartedAt,
            FinishedAt = src.FinishedAt,
        };

        public static ExerciseAnswerDto ToAnswerDto(this WordHistory src) => new()
        {
            Id = src.Id,
            WordId = src.WordId,
            Word = src.Word,
            CorrectAnswer = src.CorrectAnswer,
            SelectedAnswer = src.SelectedAnswer,
            Correct = src.Correct,
            AnswerTime = src.AnswerTime,
        };
    }
}
