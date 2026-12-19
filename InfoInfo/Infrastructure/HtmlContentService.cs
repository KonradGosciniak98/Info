using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using AngleSharp.Dom;
using AngleSharp.Html.Parser;
using Ganss.Xss;

namespace InfoInfo.Infrastructure
{
	public sealed class HtmlContentService
	{
		public const int MaxHtmlLength = 100_000;
		private const int WordsPerMinute = 200;
		private readonly HtmlSanitizer _sanitizer;

		public HtmlContentService()
		{
			_sanitizer = new HtmlSanitizer
			{
				KeepChildNodes = false,
				AllowDataAttributes = false
			};

			// Dopuszczamy tylko elementy potrzebne w treści artykułu.
			_sanitizer.AllowedTags.Clear();
			_sanitizer.AllowedTags.UnionWith(new[]
			{
								"p", "br", "hr", "div", "span",
								"h1", "h2", "h3", "h4", "h5", "h6",
								"strong", "b", "em", "i", "u", "s", "del", "ins",
								"sub", "sup", "mark", "abbr",
								"blockquote", "pre", "code", "kbd", "samp", "var",
								"ul", "ol", "li", "dl", "dt", "dd",
								"a", "figure", "figcaption",
								"table", "caption", "thead", "tbody", "tfoot",
								"tr", "th", "td", "colgroup", "col"
						});

			// Bez stylów, klas CSS, identyfikatorów i zdarzeń JavaScript.
			_sanitizer.AllowedAttributes.Clear();
			_sanitizer.AllowedAttributes.UnionWith(new[]
			{
								"href", "title", "lang", "dir",
								"colspan", "rowspan", "scope", "span",
								"start", "reversed", "value"
						});

			// Jawna konfiguracja kontroli adresów URL.
			_sanitizer.UriAttributes.Add("href");
			_sanitizer.AllowedSchemes.Clear();
			_sanitizer.AllowedSchemes.UnionWith(new[]
			{
								"http", "https", "mailto"
						});

			_sanitizer.AllowedCssProperties.Clear();

			// Dodatkowe reguły aplikacji po standardowej sanityzacji.
			_sanitizer.PostProcessNode += OnPostProcessNode;
		}

		// Oczyszcza HTML przed zapisaniem lub wyświetleniem.
		public string Sanitize(string? html)
		{
			if (html is null)
				return string.Empty;

			ValidateLength(html);

			if (string.IsNullOrWhiteSpace(html))
				return string.Empty;

			string sanitizedHtml = _sanitizer.Sanitize(html);

			// Kodowanie encji HTML może zwiększyć długość wyniku.
			ValidateLength(sanitizedHtml);

			return sanitizedHtml;
		}

		// Atrybut href może wystąpić tylko w odnośniku.
		private static void OnPostProcessNode(object? sender, PostProcessNodeEventArgs e)
		{
			if (e.Node is IElement element && element.LocalName != "a")
				element.RemoveAttribute("href");
		}

		// Wydobywa tekst z uprzednio oczyszczonego HTML.
		// Wynik jest zwykłym tekstem, a nie bezpiecznym kodem HTML.
		public string GetPlainText(string? sanitizedHtml)
		{
			if (string.IsNullOrWhiteSpace(sanitizedHtml))
				return string.Empty;

			ValidateLength(sanitizedHtml);

			var parser = new HtmlParser();
			using var document = parser.ParseDocument(sanitizedHtml);

			if (document.Body is null)
				return string.Empty;

			var result = new StringBuilder();
			var nodes = new Stack<(INode Node, bool Closing)>();
			nodes.Push((document.Body, false));

			// Iteracyjne przejście po drzewie DOM.
			// Zachowujemy granice akapitów, komórek i innych bloków.
			while (nodes.Count > 0)
			{
				var (node, closing) = nodes.Pop();

				if (closing)
				{
					result.Append(' ');
					continue;
				}

				if (node is IText textNode)
				{
					result.Append(textNode.Data);
					continue;
				}

				if (node is not IElement element)
					continue;

				if (element.LocalName is "script" or "style" or "template")
					continue;

				if (IsTextBoundary(element.LocalName))
				{
					result.Append(' ');
					nodes.Push((node, true));
				}

				foreach (var child in node.ChildNodes.Reverse())
				{
					nodes.Push((child, false));
				}
			}

			// Normalizacja białych znaków dotyczy tylko tekstu pomocniczego.
			string text = Regex.Replace(result.ToString(), @"[\s\u200B]+", " ");
			text = Regex.Replace(text, @"[\p{Cf}\p{Cc}]", string.Empty);
			text = Regex.Replace(text, @"\s+", " ");

			return text.Trim();
		}

		// Sprawdza, czy po oczyszczeniu pozostaje rzeczywista treść tekstowa.
		// Same ilustracje nie zastępują tekstu artykułu.
		public bool HasMeaningfulContent(string? sanitizedHtml)
		{
			return HasVisibleCharacter(GetPlainText(sanitizedHtml));
		}

		// Szacunkowy czas czytania, w pełnych minutach.
		public int CalculateReadingTime(string? sanitizedHtml)
		{
			string plainText = GetPlainText(sanitizedHtml);

			if (!HasVisibleCharacter(plainText))
				return 0;

			int wordCount = plainText.Split(
					' ', StringSplitOptions.RemoveEmptyEntries).Length;

			return (int)Math.Ceiling((double)wordCount / WordsPerMinute);
		}

		private static void ValidateLength(string html)
		{
			if (html.Length > MaxHtmlLength)
			{
				throw new ArgumentOutOfRangeException(nameof(html),
						$"Treść HTML nie może przekraczać {MaxHtmlLength} znaków.");
			}
		}

		private static bool HasVisibleCharacter(string text)
		{
			// Rune pozwala poprawnie obsługiwać również znaki spoza BMP.
			foreach (var rune in text.EnumerateRunes())
			{
				if (Rune.IsLetterOrDigit(rune) ||
						Rune.IsPunctuation(rune) || Rune.IsSymbol(rune))
				{
					return true;
				}
			}

			return false;
		}

		private static bool IsTextBoundary(string tagName)
		{
			return tagName is
					"p" or "br" or "hr" or "div" or "img" or
					"h1" or "h2" or "h3" or "h4" or "h5" or "h6" or
					"blockquote" or "pre" or "ul" or "ol" or "li" or
					"dl" or "dt" or "dd" or "figure" or "figcaption" or
					"table" or "caption" or "thead" or "tbody" or "tfoot" or
					"tr" or "th" or "td";
		}
	}
}
