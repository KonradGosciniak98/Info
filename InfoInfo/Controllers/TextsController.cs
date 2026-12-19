using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using InfoInfo.Data;
using InfoInfo.Infrastructure;
using InfoInfo.Models;
using InfoInfo.Models.ViewModels;

namespace InfoInfo.Controllers
{
    public class TextsController : Controller
    {
        private const long MaxFormSize = 6 * 1024 * 1024;
        private const int ThumbnailDimension = 600;

        private readonly ApplicationDbContext _context;
        private readonly ImageFileUpload _imageFileUpload;
        private readonly HtmlContentService _htmlContentService;
        private readonly ILogger<TextsController> _logger;

        public TextsController(
            ApplicationDbContext context,
            ImageFileUpload imageFileUpload,
            HtmlContentService htmlContentService,
            ILogger<TextsController> logger)
        {
            _context = context;
            _imageFileUpload = imageFileUpload;
            _htmlContentService = htmlContentService;
            _logger = logger;
        }

        // GET: Texts
        [HttpGet]
        [AllowAnonymous]
        public async Task<IActionResult> Index(
            string? Fraza,
            string? Autor,
            int? Kategoria,
            string? Klucz,
            int PageNumber = 1,
            CancellationToken cancellationToken = default)
        {
            Fraza = NormalizeFilter(Fraza);
            Autor = NormalizeFilter(Autor);
            Klucz = NormalizeFilter(Klucz);

            IQueryable<Text> publicTexts = PublicTexts();
            IQueryable<Text> query = publicTexts;

            if (Kategoria.HasValue)
                query = query.Where(t => t.CategoryId == Kategoria.Value);
            if (Autor is not null)
                query = query.Where(t => t.UserId == Autor);
            if (Fraza is not null)
                query = query.Where(t => t.Title.Contains(Fraza) ||
                                         t.Summary.Contains(Fraza) ||
                                         t.Content.Contains(Fraza));
            if (Klucz is not null)
                query = query.Where(t => t.Keywords.Contains(Klucz));

            var model = new TextIndexViewModel();
            var paging = model.TextList;
            paging.TextCount = await query.CountAsync(cancellationToken);
            paging.PageNumber = Math.Clamp(PageNumber, 1, Math.Max(1, paging.PageCount));
            paging.Author = Autor;
            paging.Phrase = Fraza;
            paging.Category = Kategoria;
            paging.Keyword = Klucz;

            model.Texts = await query
                .Include(t => t.Category)
                .Include(t => t.Author)
                .OrderByDescending(t => t.AddedDate)
                .ThenByDescending(t => t.TextId)
                .Skip((paging.PageNumber - 1) * paging.PageSize)
                .Take(paging.PageSize)
                .ToListAsync(cancellationToken);

            var categories = await _context.Categories.AsNoTracking()
                .Where(c => c.Active)
                .OrderBy(c => c.Name)
                .ThenBy(c => c.CategoryId)
                .ToListAsync(cancellationToken);
            ViewData["Category"] = new SelectList(
                categories,
                nameof(Category.CategoryId),
                nameof(Category.Name),
                Kategoria);

            var authors = await _context.Users.AsNoTracking()
                .Where(u => publicTexts.Any(t => t.UserId == u.Id))
                .OrderBy(u => u.LastName)
                .ThenBy(u => u.FirstName)
                .ThenBy(u => u.Id)
                .ToListAsync(cancellationToken);
            ViewData["Author"] = new SelectList(
                authors,
                nameof(AppUser.Id),
                nameof(AppUser.FullName),
                Autor);

            var keywords = await publicTexts
                .Select(t => t.Keywords)
                .Distinct()
                .ToListAsync(cancellationToken);
            ViewData["Keyword"] = keywords
                .SelectMany(k => (k ?? string.Empty).Split(',',
                    StringSplitOptions.RemoveEmptyEntries |
                    StringSplitOptions.TrimEntries))
                .Where(k => k.Length > 0)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(k => k, StringComparer.CurrentCultureIgnoreCase)
                .ToList();

            return View(model);
        }

        // GET: Texts/List – lista administracyjna.
        [HttpGet]
        [Authorize(Roles = "admin")]
        public async Task<IActionResult> List(CancellationToken cancellationToken)
        {
            var texts = await _context.Texts.AsNoTracking()
                .Include(t => t.Author)
                .Include(t => t.Category)
                .OrderByDescending(t => t.AddedDate)
                .ThenByDescending(t => t.TextId)
                .ToListAsync(cancellationToken);

            return View(texts);
        }

        // GET: Texts/MyTexts – własne teksty, także nieopublikowane.
        [HttpGet]
        [Authorize(Roles = "admin,author")]
        public async Task<IActionResult> MyTexts(CancellationToken cancellationToken)
        {
            string? userId = CurrentUserId();

            if (userId is null)
                return Forbid();

            var texts = await _context.Texts.AsNoTracking()
                .Where(t => t.UserId == userId)
                .Include(t => t.Author)
                .Include(t => t.Category)
                .OrderByDescending(t => t.AddedDate)
                .ThenByDescending(t => t.TextId)
                .ToListAsync(cancellationToken);

            ViewData["MyTexts"] = true;

            return View("List", texts);
        }

        // GET: Texts/Details/5
        [HttpGet]
        [AllowAnonymous]
        [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
        public async Task<IActionResult> Details(
            int? id,
            CancellationToken cancellationToken)
        {
            if (id is null || id <= 0)
                return NotFound();

            var text = await _context.Texts.AsNoTracking()
                .Include(t => t.Category)
                .Include(t => t.Author)
                .Include(t => t.Opinions)
                    .ThenInclude(o => o.Author)
                .FirstOrDefaultAsync(t => t.TextId == id.Value, cancellationToken);

            if (text is null || (!IsPublic(text) && !CanEdit(text)))
                return NotFound();

            if (!TrySanitizeStoredContent(text, out string content))
                return StoredContentError();

            text.Content = content;

            var ratings = text.Opinions
                .Where(o => o.Rating.HasValue)
                .Select(o => (int)o.Rating.GetValueOrDefault())
                .Where(r => r is >= 1 and <= 5)
                .ToList();

            var model = new TextWithOpinions
            {
                SelectedText = text,
                ReadingTime = _htmlContentService.CalculateReadingTime(content),
                CommentsCount = text.Opinions.Count,
                RatingsCount = ratings.Count,
                AverageRating = ratings.Count == 0 ? 0f : (float)ratings.Average(),
                Description = Variety.Phrase("komentarz", "komentarze", "komentarzy", text.Opinions.Count)
            };

            ViewData["IsPublic"] = IsPublic(text);
            ViewData["CanEdit"] = CanEdit(text);
            return View(model);
        }

        // GET: Texts/Create
        [HttpGet]
        [Authorize(Roles = "admin,author")]
        public async Task<IActionResult> Create(CancellationToken cancellationToken)
        {
            await PrepareCategoriesAsync(null, null, cancellationToken);
            return View(new TextCreateViewModel());
        }

        // POST: Texts/Create
        [HttpPost]
        [Authorize(Roles = "admin,author")]
        [ValidateAntiForgeryToken]
        [RequestSizeLimit(MaxFormSize)]
        [RequestFormLimits(
            ValueLengthLimit = 400_000,
            ValueCountLimit = 64,
            MultipartBodyLengthLimit = MaxFormSize)]
        public async Task<IActionResult> Create(
            TextCreateViewModel model,
            CancellationToken cancellationToken)
        {
            string? userId = CurrentUserId();
            if (userId is null || !await UserExistsAsync(userId, cancellationToken))
                return Forbid();

            model.Content = ValidateContent(model.Content);
            await ValidateCategoryAsync(model.CategoryId, null, cancellationToken);

            if (!ModelState.IsValid || model.CategoryId is null)
            {
                await PrepareCategoriesAsync(model.CategoryId, null, cancellationToken);
                return View(model);
            }

            string? graphic = null;
            if (model.Picture is not null)
            {
                var upload = await _imageFileUpload.SendFileAsync(
                    model.Picture,
                    "img",
                    ThumbnailDimension,
                    cancellationToken);
                if (!upload.Success)
                {
                    ModelState.AddModelError(nameof(model.Picture), upload.Error);
                    await PrepareCategoriesAsync(model.CategoryId, null, cancellationToken);
                    return View(model);
                }
                graphic = upload.Name;
            }

            var text = new Text
            {
                Title = model.Title.Trim(),
                Summary = model.Summary.Trim(),
                Keywords = model.Keywords?.Trim() ?? string.Empty,
                Content = model.Content,
                Graphic = graphic,
                Active = model.Active,
                CategoryId = model.CategoryId.Value,
                UserId = userId,
                AddedDate = DateTime.UtcNow
            };
            _context.Texts.Add(text);

            try
            {
                await _context.SaveChangesAsync(cancellationToken);
            }
            catch (DbUpdateException ex)
            {
                _logger.LogError(ex, "Nie udało się zapisać nowego tekstu.");
                if (graphic is not null)
                    await TryDeleteUnusedGraphicAsync(graphic, cancellationToken);
                ModelState.AddModelError(string.Empty, "Nie udało się zapisać tekstu. Spróbuj ponownie.");
                await PrepareCategoriesAsync(model.CategoryId, null, cancellationToken);
                return View(model);
            }

            return RedirectToAction(nameof(Details), new { id = text.TextId });
        }

        // GET: Texts/Edit/5
        [HttpGet]
        [Authorize(Roles = "admin,author")]
        public async Task<IActionResult> Edit(int? id, CancellationToken cancellationToken)
        {
            if (id is null || id <= 0)
                return NotFound();

            var text = await _context.Texts.AsNoTracking()
                .FirstOrDefaultAsync(t => t.TextId == id.Value, cancellationToken);
            if (text is null || !CanEdit(text))
                return NotFound();

            if (!TrySanitizeStoredContent(text, out string content))
                return StoredContentError();

            var model = new TextEditViewModel
            {
                TextId = text.TextId,
                Title = text.Title,
                Summary = text.Summary,
                Keywords = text.Keywords,
                Content = content,
                CurrentGraphic = text.Graphic,
                Active = text.Active,
                CategoryId = text.CategoryId
            };
            await PrepareCategoriesAsync(model.CategoryId, text.CategoryId, cancellationToken);
            return View(model);
        }

        // POST: Texts/Edit/5
        [HttpPost]
        [Authorize(Roles = "admin,author")]
        [ValidateAntiForgeryToken]
        [RequestSizeLimit(MaxFormSize)]
        [RequestFormLimits(
            ValueLengthLimit = 400_000,
            ValueCountLimit = 64,
            MultipartBodyLengthLimit = MaxFormSize)]
        public async Task<IActionResult> Edit(
            [FromRoute] int id,
            TextEditViewModel model,
            CancellationToken cancellationToken)
        {
            if (id <= 0 || id != model.TextId)
                return BadRequest();

            var text = await _context.Texts.FirstOrDefaultAsync(
                t => t.TextId == id,
                cancellationToken);
            if (text is null || !CanEdit(text))
                return NotFound();

            string? userId = CurrentUserId();
            if (userId is null || !await UserExistsAsync(userId, cancellationToken))
                return Forbid();

            int oldCategory = text.CategoryId;
            string? oldGraphic = text.Graphic;
            model.CurrentGraphic = oldGraphic;

            model.Content = ValidateContent(model.Content);
            await ValidateCategoryAsync(model.CategoryId, oldCategory, cancellationToken);

            if (!ModelState.IsValid || model.CategoryId is null)
            {
                await PrepareCategoriesAsync(model.CategoryId, oldCategory, cancellationToken);
                return View(model);
            }

            string? newGraphic = oldGraphic;
            if (model.Picture is not null)
            {
                var upload = await _imageFileUpload.SendFileAsync(
                    model.Picture,
                    "img",
                    ThumbnailDimension,
                    cancellationToken);
                if (!upload.Success)
                {
                    ModelState.AddModelError(nameof(model.Picture), upload.Error);
                    await PrepareCategoriesAsync(model.CategoryId, oldCategory, cancellationToken);
                    return View(model);
                }
                newGraphic = upload.Name;
            }
            else if (model.RemoveGraphic)
            {
                newGraphic = null;
            }

            // Encja jest śledzona przez EF Core. Nie wywołujemy Update().
            text.Title = model.Title.Trim();
            text.Summary = model.Summary.Trim();
            text.Keywords = model.Keywords?.Trim() ?? string.Empty;
            text.Content = model.Content;
            text.Graphic = newGraphic;
            text.Active = model.Active;
            text.CategoryId = model.CategoryId.Value;
            // UserId i AddedDate pozostają bez zmian.

            try
            {
                await _context.SaveChangesAsync(cancellationToken);
            }
            catch (DbUpdateConcurrencyException ex)
            {
                _logger.LogWarning(ex, "Konflikt podczas edycji tekstu {TextId}.", id);
                if (!string.IsNullOrWhiteSpace(newGraphic) &&
                    !string.Equals(oldGraphic, newGraphic, StringComparison.Ordinal))
                {
                    await TryDeleteUnusedGraphicAsync(newGraphic, cancellationToken);
                }
                return Conflict("Tekst został zmieniony lub usunięty. Otwórz formularz ponownie.");
            }
            catch (DbUpdateException ex)
            {
                _logger.LogError(ex, "Nie udało się zmienić tekstu {TextId}.", id);
                ModelState.AddModelError(string.Empty, "Nie udało się zapisać zmian. Spróbuj ponownie.");
                await PrepareCategoriesAsync(model.CategoryId, oldCategory, cancellationToken);
                return View(model);
            }

            if (!string.IsNullOrWhiteSpace(oldGraphic) &&
                !string.Equals(oldGraphic, newGraphic, StringComparison.Ordinal))
            {
                await TryDeleteUnusedGraphicAsync(oldGraphic, cancellationToken);
            }

            return RedirectToAction(nameof(Details), new { id });
        }

        // GET: Texts/Delete/5
        [HttpGet]
        [Authorize(Roles = "admin")]
        public async Task<IActionResult> Delete(int? id, CancellationToken cancellationToken)
        {
            if (id is null || id <= 0)
                return NotFound();

            var text = await _context.Texts.AsNoTracking()
                .Include(t => t.Author)
                .Include(t => t.Category)
                .FirstOrDefaultAsync(t => t.TextId == id.Value, cancellationToken);

            return text is null ? NotFound() : View(text);
        }

        // POST: Texts/Delete/5 – wyłącznie administrator.
        [HttpPost, ActionName("Delete")]
        [Authorize(Roles = "admin")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> DeleteConfirmed(
            [FromRoute] int id,
            CancellationToken cancellationToken)
        {
            if (id <= 0)
                return BadRequest();

            var text = await _context.Texts.FirstOrDefaultAsync(
                t => t.TextId == id,
                cancellationToken);
            if (text is null)
                return NotFound();

            string? oldGraphic = text.Graphic;
            _context.Texts.Remove(text);

            try
            {
                // Opinie są usuwane kaskadowo zgodnie z konfiguracją EF Core.
                await _context.SaveChangesAsync(cancellationToken);
            }
            catch (DbUpdateConcurrencyException ex)
            {
                _logger.LogWarning(ex, "Konflikt podczas usuwania tekstu {TextId}.", id);
                return Conflict("Tekst został zmieniony lub usunięty.");
            }
            catch (DbUpdateException ex)
            {
                _logger.LogError(ex, "Nie udało się usunąć tekstu {TextId}.", id);
                return Problem(statusCode: 500, detail: "Nie udało się usunąć tekstu.");
            }

            if (!string.IsNullOrWhiteSpace(oldGraphic))
            {
                await TryDeleteUnusedGraphicAsync(oldGraphic, cancellationToken);
            }

            return RedirectToAction(nameof(List));
        }

        private async Task PrepareCategoriesAsync(
            int? selectedId,
            int? currentId,
            CancellationToken cancellationToken)
        {
            var categories = await _context.Categories.AsNoTracking()
                .Where(c => c.Active || c.CategoryId == currentId)
                .OrderBy(c => c.Name)
                .ThenBy(c => c.CategoryId)
                .ToListAsync(cancellationToken);

            ViewData["CategoryId"] = new SelectList(
                categories.Select(c => new
                {
                    c.CategoryId,
                    Name = c.Active ? c.Name : c.Name + " (nieaktywna)"
                }),
                "CategoryId",
                "Name",
                selectedId);
        }

        private Task<bool> UserExistsAsync(string userId, CancellationToken cancellationToken) =>
            _context.Users.AnyAsync(u => u.Id == userId, cancellationToken);

        private async Task ValidateCategoryAsync(
            int? selectedId,
            int? currentId,
            CancellationToken cancellationToken)
        {
            if (selectedId is null || selectedId <= 0)
                return; // Required i Range obsługują te przypadki.

            if (!await _context.Categories.AnyAsync(
                c => c.CategoryId == selectedId.Value &&
                     (c.Active || c.CategoryId == currentId),
                cancellationToken))
            {
                ModelState.AddModelError(
                    nameof(TextCreateViewModel.CategoryId),
                    "Wybrana kategoria nie istnieje lub jest nieaktywna.");
            }
        }

        private string ValidateContent(string? html)
        {
            const string key = nameof(TextCreateViewModel.Content);
            string content;

            try
            {
                content = _htmlContentService.Sanitize(html);
            }
            catch (ArgumentOutOfRangeException)
            {
                ModelState.SetModelValue(key, string.Empty, string.Empty);
                ModelState.AddModelError(key, "Treść artykułu jest zbyt długa.");
                return string.Empty;
            }

            ModelState.SetModelValue(key, content, content);

            if (!_htmlContentService.HasMeaningfulContent(content) &&
                (ModelState[key]?.Errors.Count ?? 0) == 0)
            {
                ModelState.AddModelError(key, "Treść artykułu nie może być pusta.");
            }

            return content;
        }

        private bool TrySanitizeStoredContent(Text text, out string content)
        {
            try
            {
                content = _htmlContentService.Sanitize(text.Content);
                return true;
            }
            catch (ArgumentOutOfRangeException ex)
            {
                _logger.LogWarning(ex, "Zbyt długa treść zapisanego tekstu {TextId}.", text.TextId);
                content = string.Empty;
                return false;
            }
        }

        private IActionResult StoredContentError() => Problem(
            statusCode: 422,
            detail: "Nie można bezpiecznie przetworzyć zapisanej treści. Skontaktuj się z administratorem.");

        private async Task TryDeleteUnusedGraphicAsync(
            string fileName,
            CancellationToken cancellationToken)
        {
            try
            {
                if (!await _context.Texts.AsNoTracking()
                    .AnyAsync(t => t.Graphic == fileName, cancellationToken))
                {
                    _imageFileUpload.DeleteFile(fileName, "img");
                }
            }
            catch (Exception ex)
            {
                // Błąd konserwacji pliku nie zmienia wyniku operacji w bazie.
                _logger.LogWarning(ex, "Nie udało się zweryfikować użycia grafiki {FileName}.", fileName);
            }
        }

        private IQueryable<Text> PublicTexts() => _context.Texts.AsNoTracking()
            .Where(t => t.Active && t.Category != null && t.Category.Active);

        private static string? NormalizeFilter(string? value) =>
            string.IsNullOrWhiteSpace(value) ? null : value.Trim();

        private string? CurrentUserId()
        {
            string? id = User.FindFirstValue(ClaimTypes.NameIdentifier);
            return string.IsNullOrWhiteSpace(id) ? null : id;
        }

        private static bool IsPublic(Text text) =>
            text.Active && text.Category?.Active == true;

        private bool CanEdit(Text text)
        {
            string? userId = CurrentUserId();
            return User.Identity?.IsAuthenticated == true && userId is not null &&
                   (User.IsInRole("admin") || (User.IsInRole("author") &&
                    string.Equals(text.UserId, userId, StringComparison.Ordinal)));
        }
    }
}
