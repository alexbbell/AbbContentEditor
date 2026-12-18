namespace AbbContentEditor.Models
{
    public class SiteContent
    {
        public string morelink { get; set; } = string.Empty;
        public string fullname { get; set; } = string.Empty;
        public Main main { get; set; } = null!;
        public Menu menu { get; set; } = null!;
        public Skills skills { get; set; } = null!;
        public Work work { get; set; } = null!;
        public Education education{ get; set; } = null!;

        public TheGame theGame {  get; set; } = null!;
    }

    public class Menu
    {
        public string position { get; set; } = string.Empty;
        public string resume { get; set; } = string.Empty;
        public string contacts { get; set; } = string.Empty;
        public string sitemap { get; set; } = string.Empty;
        public string home{ get; set; } = string.Empty;
        public string experience { get; set; } = string.Empty;
        public string skills { get; set; } = string.Empty;
        public string blogs { get; set; } = string.Empty;
        public string about { get; set; } = string.Empty;
        public string education { get; set; } = string.Empty;
        public string math { get; set; } = string.Empty;
        // public string gallery { get; set; }
        // public string lngmngr { get; set; }

    }


    public class Skills
    {
        public string title { get; set; } = string.Empty;
        public IList<Skill> content { get; set; } = [];
    }
    public class Skill
    {
        public string name { get; set; } = string.Empty;
        public string description { get; set; } = string.Empty;
    }

    public class Education
    {
        public string title { get; set; } = string.Empty;
        public IList<EducationItem> content { get; set; } = [];
    }

    public class Main
    {
        public string greeting { get; set; } = string.Empty;
        public string beforename { get; set; } = string.Empty;
        public string name { get; set; } = string.Empty;
        public string position { get; set; } = string.Empty;
        public string titleAbout { get; set; } = string.Empty;
        public string description { get; set; } = string.Empty;
        public string image { get; set; } = string.Empty;
        public string bio { get; set; } = string.Empty;
        public string email { get; set; } = string.Empty;
        public string phone { get; set; } = string.Empty;
        public string address { get; set; } = string.Empty;
        public string about { get; set; } = string.Empty;
        public string website { get; set; } = string.Empty;
        public string resumedownload { get; set; } = string.Empty;
        public IList<Social> social { get; set; } = [];

    }

    public class Social
    {
        public string name { get; set; } = string.Empty;
        public string url { get; set; } = string.Empty;
        public string className { get; set; } = string.Empty;

    }

    public class Work
    {
        public string title { get; set; } = string.Empty;
        public IList<WorkItem> content { get; set; } = [];

    }

    public class WorkItem
    {
        public string company { get; set; } = string.Empty;
        public string title { get; set; } = string.Empty;
        public string years { get; set; } = string.Empty;
        public string description { get; set; } = string.Empty;

    }

    public class EducationItem
    {
        public string school { get; set; } = string.Empty;
        public string degree { get; set; } = string.Empty;
        public string graduated { get; set; } = string.Empty;
        public string description { get; set; } = string.Empty;

    }

    public class TheGame
    {
        public string chooseAnwer { get; set; } = string.Empty;
        public string next { get; set; } = string.Empty;

        public string gameTitle { get; set; } = string.Empty;
        public string settings { get; set; } = string.Empty;
        public string action { get; set; } = string.Empty;
        public string addition { get; set; } = string.Empty;
        public string subtraction { get; set; } = string.Empty;
        public string multiplication { get; set; } = string.Empty;
        public string division { get; set; } = string.Empty;
        public string minValue { get; set; } = string.Empty;
        public string maxValue { get; set; } = string.Empty;
        public string errorMinMaxText { get; set; } = string.Empty;

    }

}

