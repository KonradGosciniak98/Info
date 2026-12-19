using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using SkiaSharp;

namespace InfoInfo.Infrastructure
{
	public class ImageFileUpload
	{
		private const long MaxFileSize = 5 * 1024 * 1024;
		private const int MaxInputDimension = 6000;
		private const long MaxPixelCount = 24_000_000;
		private const int MaxArticleDimension = 1920;
		private const int MaxProfileDimension = 800;
		private const int MaxContentDimension = 2560;
		public const string ContentDirectory = "content";
		private const int JpegQuality = 90;

		private readonly IWebHostEnvironment _environment;
		private readonly ILogger<ImageFileUpload> _logger;

		public ImageFileUpload(
				IWebHostEnvironment environment,
				ILogger<ImageFileUpload> logger)
		{
			_environment = environment;
			_logger = logger;
		}

		// Grafiki główne artykułów i zdjęcia profilowe.
		public Task<FileSendResult> SendFileAsync(
				IFormFile? picture,
				string destination,
				int width,
				CancellationToken cancellationToken = default)
		{
			int maxDimension = destination switch
			{
				"img" => MaxArticleDimension,
				"photo" => MaxProfileDimension,
				_ => throw new ArgumentException(
						"Niedozwolony katalog docelowy.", nameof(destination))
			};

			ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);
			ArgumentOutOfRangeException.ThrowIfGreaterThan(width, maxDimension);

			return ProcessImageAsync(picture, destination, maxDimension,
					width, cancellationToken);
		}

		// Ilustracje w treści artykułu – bez tworzenia miniatury.
		public Task<FileSendResult> SendContentImageAsync(
				IFormFile? picture,
				CancellationToken cancellationToken = default)
		{
			return ProcessImageAsync(picture, ContentDirectory,
					MaxContentDimension, null, cancellationToken);
		}

		// Wspólny mechanizm przetwarzania wszystkich rodzajów obrazów.
		private async Task<FileSendResult> ProcessImageAsync(
				IFormFile? picture,
				string destination,
				int maxDimension,
				int? thumbnailDimension,
				CancellationToken cancellationToken)
		{
			cancellationToken.ThrowIfCancellationRequested();

			if (picture is null || picture.Length <= 0)
				return FileSendResult.Fail("Nie wybrano pliku graficznego.");

			if (picture.Length > MaxFileSize)
				return FileSendResult.Fail("Rozmiar pliku nie może przekraczać 5 MiB.");

			string extension = Path.GetExtension(picture.FileName)
					.ToLowerInvariant();

			if (!IsAllowedExtension(extension))
				return FileSendResult.Fail("Niedozwolone rozszerzenie pliku graficznego.");

			string? mainFilePath = null;
			string? miniFilePath = null;
			bool mainCreated = false;
			bool miniCreated = false;
			bool success = false;

			try
			{
				// IFormFile jest buforowany przez ASP.NET Core. Kopiujemy
				// ograniczony rozmiarem plik do strumienia z dostępem swobodnym.
				using var input = new MemoryStream();
				await picture.CopyToAsync(input, cancellationToken);
				if (input.Length <= 0 || input.Length > MaxFileSize)
					return FileSendResult.Fail("Nieprawidłowy rozmiar pliku.");

				input.Position = 0;
				using var codec = SKCodec.Create(input);
				if (codec is null)
					return FileSendResult.Fail("Plik nie jest poprawnym obrazem.");

				// Format ustalamy na podstawie zawartości, nie deklarowanego MIME.
				SKEncodedImageFormat format = codec.EncodedFormat;
				if (!MatchesFormat(extension, format))
					return FileSendResult.Fail(
							"Zawartość pliku nie odpowiada jego rozszerzeniu.");

				// Kontrola wymiarów przed alokacją pełnej mapy bitowej.
				SKImageInfo info = codec.Info;
				if (!AreDimensionsAllowed(info.Width, info.Height))
					return FileSendResult.Fail(
							"Obraz ma zbyt duże lub nieprawidłowe wymiary. " +
							"Limit: 6000 × 6000 pikseli oraz 24 mln pikseli łącznie.");

				cancellationToken.ThrowIfCancellationRequested();

				// Dekodujemy tylko pierwszą klatkę, w przestrzeni sRGB.
				// Premul zachowuje przezroczystość i pozwala poprawnie skalować.
				using var colorSpace = SKColorSpace.CreateSrgb();
				var decodeInfo = new SKImageInfo(info.Width, info.Height,
						SKColorType.Rgba8888, SKAlphaType.Premul, colorSpace);

				using var bitmap = new SKBitmap(decodeInfo);
				if (bitmap.GetPixels() == IntPtr.Zero)
					return FileSendResult.Fail("Nie udało się utworzyć mapy bitowej.");

				SKCodecResult decodeResult = codec.GetPixels(
						bitmap.Info, bitmap.GetPixels(), bitmap.RowBytes,
						new SKCodecOptions(0));

				// Nie akceptujemy obrazów zdekodowanych tylko częściowo.
				if (decodeResult != SKCodecResult.Success)
					return FileSendResult.Fail(
							"Plik nie jest poprawnym obrazem lub jest uszkodzony.");

				cancellationToken.ThrowIfCancellationRequested();
				SKEncodedOrigin origin = codec.EncodedOrigin;
				bitmap.SetImmutable();
				using var image = SKImage.FromBitmap(bitmap);
				if (image is null)
					return FileSendResult.Fail("Nie udało się odczytać obrazu.");

				// JPEG pozostaje JPEG; PNG, GIF i WebP zapisujemy jako PNG.
				bool isJpeg = format == SKEncodedImageFormat.Jpeg;
				SKEncodedImageFormat outputFormat = isJpeg
						? SKEncodedImageFormat.Jpeg : SKEncodedImageFormat.Png;
				string outputExtension = isJpeg ? ".jpg" : ".png";
				string fileName = $"{Guid.NewGuid():N}{outputExtension}";

				// Kodujemy nowe mapy bitowe. Nie kopiujemy oryginalnego
				// pliku ani jego EXIF, GPS, IPTC lub XMP.
				using var mainBuffer = new MemoryStream();
				using var miniBuffer = thumbnailDimension.HasValue
						? new MemoryStream() : null;

				using (var mainImage = RenderImage(image, origin,
						maxDimension, colorSpace))
				{
					if (!mainImage.Encode(mainBuffer, outputFormat, JpegQuality))
						return FileSendResult.Fail("Nie udało się zakodować obrazu.");
				}
				mainBuffer.Position = 0;

				cancellationToken.ThrowIfCancellationRequested();

				if (thumbnailDimension is int thumbnailSize && miniBuffer is not null)
				{
					// Miniaturę tworzymy bezpośrednio z obrazu wejściowego,
					// aby nie skalować tych samych pikseli dwukrotnie.
					using var thumbnail = RenderImage(image, origin,
							thumbnailSize, colorSpace);
					if (!thumbnail.Encode(miniBuffer, outputFormat, JpegQuality))
						return FileSendResult.Fail("Nie udało się zakodować miniatury.");

					miniBuffer.Position = 0;
				}

				cancellationToken.ThrowIfCancellationRequested();

				string mainDirectory = Path.Combine(
						_environment.WebRootPath, destination);
				Directory.CreateDirectory(mainDirectory);
				mainFilePath = Path.Combine(mainDirectory, fileName);

				// Katalog mini tworzymy wyłącznie wtedy, gdy jest potrzebny.
				if (miniBuffer is not null)
				{
					string miniDirectory = Path.Combine(mainDirectory, "mini");
					Directory.CreateDirectory(miniDirectory);
					miniFilePath = Path.Combine(miniDirectory, fileName);
				}

				// CreateNew nie pozwala nadpisać istniejącego pliku.
				await using (var output = OpenNewFile(mainFilePath))
				{
					mainCreated = true;
					await mainBuffer.CopyToAsync(output, cancellationToken);
				}

				if (miniBuffer is not null && miniFilePath is not null)
				{
					await using var output = OpenNewFile(miniFilePath);
					miniCreated = true;
					await miniBuffer.CopyToAsync(output, cancellationToken);
				}

				cancellationToken.ThrowIfCancellationRequested();

				success = true;
				return FileSendResult.Ok(fileName);
			}
			catch (OperationCanceledException)
			{
				// Anulowanie żądania nie jest błędem walidacji pliku.
				throw;
			}
			catch (Exception ex) when (ex is not OutOfMemoryException)
			{
				_logger.LogError(ex,
						"Nie udało się przetworzyć obrazu w katalogu {Destination}.",
						destination);

				return FileSendResult.Fail("Nie udało się przetworzyć obrazu.");
			}
			finally
			{
				// W przypadku błędu usuwamy wyłącznie pliki utworzone
				// przez bieżącą operację.
				if (!success)
				{
					if (mainCreated && mainFilePath is not null)
						TryDeleteFile(mainFilePath);

					if (miniCreated && miniFilePath is not null)
						TryDeleteFile(miniFilePath);
				}
			}
		}

		// Usuwanie grafiki głównej lub zdjęcia profilowego wraz z miniaturą.
		public bool DeleteFile(string? fileName, string destination)
		{
			if (destination is not ("img" or "photo"))
				throw new ArgumentException(
						"Niedozwolony katalog docelowy.", nameof(destination));

			return DeleteImage(fileName, destination, hasThumbnail: true);
		}

		// Usuwanie pojedynczej ilustracji wewnętrznej.
		public bool DeleteContentImage(string? fileName)
		{
			return DeleteImage(fileName, ContentDirectory, hasThumbnail: false);
		}

		private bool DeleteImage(
				string? fileName, string destination, bool hasThumbnail)
		{
			if (string.IsNullOrWhiteSpace(fileName))
				return true;

			bool validName = destination == ContentDirectory
					? IsContentImageFileName(fileName)
					: IsGeneratedFileName(fileName);

			if (!validName)
			{
				_logger.LogWarning(
						"Pominięto usunięcie pliku o niedozwolonej nazwie.");
				return false;
			}

			string directory = Path.Combine(
					_environment.WebRootPath, destination);

			bool mainDeleted = TryDeleteFile(Path.Combine(directory, fileName));

			if (!hasThumbnail)
				return mainDeleted;

			bool miniDeleted = TryDeleteFile(
					Path.Combine(directory, "mini", fileName));

			return mainDeleted && miniDeleted;
		}

		// Sprawdzenie formatu nazwy ilustracji (również dla sanityzatora HTML).
		// Nie potwierdza istnienia pliku ani prawa do jego wykorzystania.
		public static bool IsContentImageFileName(string? fileName)
		{
			if (fileName is null || fileName.Length != 36)
				return false;

			string extension = fileName[32..];

			return (extension is ".jpg" or ".png") &&
					Guid.TryParseExact(fileName[..32], "N", out Guid id) &&
					string.Equals(fileName, $"{id:N}{extension}",
							StringComparison.Ordinal);
		}

		private static bool AreDimensionsAllowed(int width, int height)
		{
			return width > 0 && height > 0 &&
					width <= MaxInputDimension && height <= MaxInputDimension &&
					(long)width * height <= MaxPixelCount;
		}

		private static FileStream OpenNewFile(string path)
		{
			return new FileStream(path, FileMode.CreateNew, FileAccess.Write,
					FileShare.None, 81920, FileOptions.Asynchronous);
		}

		private static bool IsAllowedExtension(string extension)
		{
			return extension is ".jpg" or ".jpeg" or ".png" or ".gif" or ".webp";
		}

		private static bool MatchesFormat(
				string extension, SKEncodedImageFormat format)
		{
			return extension switch
			{
				".jpg" or ".jpeg" => format == SKEncodedImageFormat.Jpeg,
				".png" => format == SKEncodedImageFormat.Png,
				".gif" => format == SKEncodedImageFormat.Gif,
				".webp" => format == SKEncodedImageFormat.Webp,
				_ => false
			};
		}

		// Tworzenie nowej mapy bitowej o prawidłowej orientacji i rozmiarze.
		private static SKBitmap RenderImage(
				SKImage source, SKEncodedOrigin origin, int maxDimension,
				SKColorSpace colorSpace)
		{
			int sourceWidth = source.Width;
			int sourceHeight = source.Height;

			// Orientacje EXIF 5–8 zamieniają szerokość z wysokością.
			bool swapDimensions = origin is SKEncodedOrigin.LeftTop
					or SKEncodedOrigin.RightTop or SKEncodedOrigin.RightBottom
					or SKEncodedOrigin.LeftBottom;

			int orientedWidth = swapDimensions ? sourceHeight : sourceWidth;
			int orientedHeight = swapDimensions ? sourceWidth : sourceHeight;

			// Nigdy nie powiększamy małego obrazu.
			double scale = Math.Min(1.0,
					(double)maxDimension / Math.Max(orientedWidth, orientedHeight));

			int width = Math.Max(1, (int)Math.Round(orientedWidth * scale));
			int height = Math.Max(1, (int)Math.Round(orientedHeight * scale));

			var info = new SKImageInfo(width, height,
					SKColorType.Rgba8888, SKAlphaType.Premul, colorSpace);
			var result = new SKBitmap(info);

			try
			{
				if (result.GetPixels() == IntPtr.Zero)
					throw new InvalidOperationException("Nie udało się utworzyć obrazu.");

				using var canvas = new SKCanvas(result);
				canvas.Clear(SKColors.Transparent);

				// Macierz orientacji, następnie skala w osiach obrazu docelowego.
				// Współrzędne odnoszą się do krawędzi obrazu, nie indeksów pikseli.
				float sx = (float)width / orientedWidth;
				float sy = (float)height / orientedHeight;
				SKMatrix matrix = GetOrientationMatrix(origin,
						sourceWidth, sourceHeight, sx, sy);
				canvas.SetMatrix(matrix);

				// W rozmiarze 1:1 nie filtrujemy obrazu. Przy zmniejszaniu
				// używamy interpolacji kubicznej Mitchell.
				var sampling = scale == 1.0
						? new SKSamplingOptions(SKFilterMode.Nearest)
						: new SKSamplingOptions(SKCubicResampler.Mitchell);
				canvas.DrawImage(source, 0, 0, sampling);
				canvas.Flush();
				return result;
			}
			catch
			{
				result.Dispose();
				throw;
			}
		}

		// Wszystkie osiem orientacji EXIF, również odbicia lustrzane.
		private static SKMatrix GetOrientationMatrix(
				SKEncodedOrigin origin, int width, int height, float sx, float sy)
		{
			// Macierz afiniczna: x' = a*x + b*y + c; y' = d*x + e*y + f.
			(float a, float b, float c, float d, float e, float f) = origin switch
			{
				SKEncodedOrigin.TopRight => (-1f, 0f, width, 0f, 1f, 0f),
				SKEncodedOrigin.BottomRight => (-1f, 0f, width, 0f, -1f, height),
				SKEncodedOrigin.BottomLeft => (1f, 0f, 0f, 0f, -1f, height),
				SKEncodedOrigin.LeftTop => (0f, 1f, 0f, 1f, 0f, 0f),
				SKEncodedOrigin.RightTop => (0f, -1f, height, 1f, 0f, 0f),
				SKEncodedOrigin.RightBottom => (0f, -1f, height, -1f, 0f, width),
				SKEncodedOrigin.LeftBottom => (0f, 1f, 0f, -1f, 0f, width),
				_ => (1f, 0f, 0f, 0f, 1f, 0f)
			};

			return new SKMatrix(new float[]
			{
								sx * a, sx * b, sx * c,
								sy * d, sy * e, sy * f,
								0f, 0f, 1f
			});
		}

		private static bool IsGeneratedFileName(string fileName)
		{
			if (fileName.Contains('/') || fileName.Contains('\\') ||
					Path.GetFileName(fileName) != fileName)
				return false;

			string extension = Path.GetExtension(fileName).ToLowerInvariant();
			string name = Path.GetFileNameWithoutExtension(fileName);

			// Obsługa nowych oraz starszych nazw GUID z łącznikami.
			return IsAllowedExtension(extension) &&
					(Guid.TryParseExact(name, "N", out _) ||
					 Guid.TryParseExact(name, "D", out _));
		}

		private bool TryDeleteFile(string path)
		{
			try
			{
				File.Delete(path);
				return true;
			}
			catch (DirectoryNotFoundException)
			{
				// Katalog (a więc także plik) nie istnieje.
				return true;
			}
			catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
			{
				_logger.LogError(ex, "Nie udało się usunąć pliku {Path}.", path);
				return false;
			}
		}
	}
}
