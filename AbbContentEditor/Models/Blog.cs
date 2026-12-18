namespace AbbContentEditor.Models
{

    public abstract class BaseClass
    {
        public int Id { get; set; }
        public string Title { get; set; } = string.Empty;
        public DateTime? PubDate { get; set; }
        public DateTime UpdDate { get; set; } = DateTime.UtcNow;

    }


    public class Blog : BaseClass
    {        
        public string Preview { get; set; } = string.Empty;
        public string TheText { get; set; } = string.Empty;
        public string ImageUrl { get; set; } = string.Empty;
        public int? CategoryId { get; set; }
        public Category? Category { get; set; }

        public Boolean IsDeleted {  get; set; }
    }

    public class BlogListItem : BaseClass
    {
        public string Preview { get; set; } = string.Empty;
        public string ImageUrl { get; set; } = string.Empty;
        public string? CategoryName {  get; set; }
        public int? CategoryId { get; set;}
        public Boolean IsDeleted { get; set; }  
    }

    public class BlogListItemUser: BlogListItem
    {     
        public string TheText { get; set;} = string.Empty;
    }
    public class BlogListItemsResponse
    {
        public IEnumerable<BlogListItem> BlogItems {get; set;} = [];
        public int Total { get; set;}
    }

}
