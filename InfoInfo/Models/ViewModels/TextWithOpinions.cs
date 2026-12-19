namespace InfoInfo.Models.ViewModels
{
    public class TextWithOpinions
    {
        // Tekst wybrany do wyświetlenia
        public required Text SelectedText { get; set; }

        // Szacunkowy czas czytania tekstu w minutach
        public int ReadingTime { get; set; }

        // Liczba komentarzy dotyczących tekstu
        public int CommentsCount { get; set; }

        // Liczba wystawionych ocen
        public int RatingsCount { get; set; }

        // Średnia wystawionych ocen
        public float AverageRating { get; set; }

        // Odmieniona forma wyrazu "komentarz"
        public string Description { get; set; } = string.Empty;
    }
}
