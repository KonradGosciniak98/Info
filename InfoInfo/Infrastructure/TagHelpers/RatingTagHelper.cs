using System.Globalization;
using Microsoft.AspNetCore.Razor.TagHelpers;

namespace InfoInfo.Infrastructure.TagHelpers
{
	[HtmlTargetElement("star-rating")]
	public class RatingTagHelper : TagHelper
	{
		private const int MaxRating = 5;

		public int RatingCount { get; set; }
		public double? RatingAvg { get; set; }

		public override void Process(
				TagHelperContext context,
				TagHelperOutput output)
		{
			output.TagName = "span";
			output.TagMode = TagMode.StartTagAndEndTag;
			output.Attributes.SetAttribute("role", "img");

			double rating = RatingAvg.GetValueOrDefault();
			string description;

			if (RatingCount == 0)
			{
				rating = 0;
				description = "Brak ocen.";
			}
			else if (RatingCount < 0 || !double.IsFinite(rating) ||
							 rating < 1 || rating > MaxRating)
			{
				rating = 0;
				description = "Ocena niedostępna.";
			}
			else
			{
				string formattedRating = rating.ToString(
						"0.##", CultureInfo.GetCultureInfo("pl-PL"));

				description = $"Średnia ocena: {formattedRating} na {MaxRating}. " +
											$"Liczba ocen: {RatingCount}.";
			}

			output.Attributes.SetAttribute("aria-label", description);
			output.Content.SetHtmlContent(GenerateStars(rating));
		}

		private static string GenerateStars(double rating)
		{
			// Zaokrąglenie do najbliższej połowy gwiazdki.
			int halfUnits = (int)Math.Round(
					rating * 2, MidpointRounding.AwayFromZero);

			int fullStars = halfUnits / 2;
			bool hasHalfStar = halfUnits % 2 != 0;
			int emptyStars = MaxRating - fullStars -
											 (hasHalfStar ? 1 : 0);

			return FullStar(fullStars) +
						 (hasHalfStar ? HalfStar() : string.Empty) +
						 EmptyStar(emptyStars);
		}

		private static string EmptyStar(int count)
		{
			return string.Concat(Enumerable.Repeat(
					"<i class=\"bi bi-star me-1\" aria-hidden=\"true\"></i>",
					count));
		}

		private static string HalfStar()
		{
			return "<i class=\"bi bi-star-half me-1\" aria-hidden=\"true\"></i>";
		}

		private static string FullStar(int count)
		{
			return string.Concat(Enumerable.Repeat(
					"<i class=\"bi bi-star-fill me-1\" aria-hidden=\"true\"></i>",
					count));
		}
	}
}
