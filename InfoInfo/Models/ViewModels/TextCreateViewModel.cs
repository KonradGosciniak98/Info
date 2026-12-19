using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Http;

namespace InfoInfo.Models.ViewModels
{
    public class TextCreateViewModel
    {
        [Required(ErrorMessage = "Tytuł jest wymagany.")]
        [Display(Name = "Tytuł tekstu:")]
        [StringLength(75,
            ErrorMessage = "Tytuł tekstu nie może przekraczać 75 znaków.")]
        public string Title { get; set; } = string.Empty;

        [Required(ErrorMessage = "Streszczenie jest wymagane.")]
        [Display(Name = "Streszczenie tekstu:")]
        [StringLength(255,
            ErrorMessage = "Streszczenie nie może przekraczać 255 znaków.")]
        [DataType(DataType.MultilineText)]
        public string Summary { get; set; } = string.Empty;

        [Display(Name = "Słowa kluczowe:")]
        [StringLength(255,
            ErrorMessage = "Słowa kluczowe nie mogą być dłuższe niż 255 znaków.")]
        public string? Keywords { get; set; }

        [Required(ErrorMessage = "Treść jest wymagana.")]
        [Display(Name = "Treść tekstu:")]
        [DataType(DataType.MultilineText)]
        public string Content { get; set; } = string.Empty;

        [Display(Name = "Grafika do tekstu:")]
        public IFormFile? Picture { get; set; }

        [Display(Name = "Czy wyświetlać?")]
        public bool Active { get; set; } = true;

        [Required(ErrorMessage = "Wybierz kategorię tekstu.")]
        [Range(1, int.MaxValue, ErrorMessage = "Wybierz prawidłową kategorię tekstu.")]
        [Display(Name = "Kategoria tekstu:")]
        public int? CategoryId { get; set; }
    }
}
