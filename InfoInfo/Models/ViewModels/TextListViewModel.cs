namespace InfoInfo.Models.ViewModels
{
    public class TextListViewModel
    {
        // Liczba wszystkich znalezionych artykułów
        public int TextCount { get; set; }

        // Maksymalna liczba artykułów na stronie
        public int PageSize { get; }

        // Numer aktualnie wyświetlanej strony
        public int PageNumber { get; set; } = 1;

        // Wyliczana liczba wszystkich stron
        public int PageCount =>
            (int)Math.Ceiling((double)TextCount / PageSize);

        // Kryteria wyszukiwania
        public int? Category { get; set; }
        public string? Author { get; set; }
        public string? Phrase { get; set; }
        public string? Keyword { get; set; }

        // Konstruktor
        public TextListViewModel(int pageSize = 5)
        {
            if (pageSize <= 0)
                throw new ArgumentOutOfRangeException(nameof(pageSize));

            PageSize = pageSize;
        }
    }
}
