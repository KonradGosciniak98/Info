using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using InfoInfo.Data;
using InfoInfo.Infrastructure;
using InfoInfo.Models;
using InfoInfo.Models.ViewModels;

namespace InfoInfo.Controllers
{
    public class TextsController : Controller
    {
        private readonly ApplicationDbContext _context;

        public TextsController(ApplicationDbContext context)
        {
            _context = context;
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

            var ratings = text.Opinions
                .Where(o => o.Rating.HasValue)
                .Select(o => (int)o.Rating.GetValueOrDefault())
                .Where(r => r is >= 1 and <= 5)
                .ToList();

            var model = new TextWithOpinions
            {
                SelectedText = text,
                ReadingTime = CalculateReadingTime(text.Content),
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
        public IActionResult Create()
        {
            return View();
        }

        // POST: Texts/Create
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Create([Bind("TextId,Title,Summary,Keywords,Content,Graphic,Active,AddedDate,CategoryId,Category,UserId,Author,Opinions")] Text text)
        {
            if (ModelState.IsValid)
            {
                _context.Add(text);
                await _context.SaveChangesAsync();
                return RedirectToAction(nameof(Index));
            }
            return View(text);
        }

        // GET: Texts/Edit/5
        public async Task<IActionResult> Edit(int? id)
        {
            if (id == null)
            {
                return NotFound();
            }

            var text = await _context.Texts.FindAsync(id);
            if (text == null)
            {
                return NotFound();
            }
            return View(text);
        }

        // POST: Texts/Edit/5
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Edit(int? id, [Bind("TextId,Title,Summary,Keywords,Content,Graphic,Active,AddedDate,CategoryId,Category,UserId,Author,Opinions")] Text text)
        {
            if (id != text.TextId)
            {
                return NotFound();
            }

            if (ModelState.IsValid)
            {
                try
                {
                    _context.Update(text);
                    await _context.SaveChangesAsync();
                }
                catch (DbUpdateConcurrencyException)
                {
                    if (!TextExists(text.TextId))
                    {
                        return NotFound();
                    }
                    else
                    {
                        throw;
                    }
                }
                return RedirectToAction(nameof(Index));
            }
            return View(text);
        }

        // GET: Texts/Delete/5
        public async Task<IActionResult> Delete(int? id)
        {
            if (id == null)
            {
                return NotFound();
            }

            var text = await _context.Texts
                .FirstOrDefaultAsync(m => m.TextId == id);
            if (text == null)
            {
                return NotFound();
            }

            return View(text);
        }

        // POST: Texts/Delete/5
        [HttpPost, ActionName("Delete")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> DeleteConfirmed(int? id)
        {
            var text = await _context.Texts.FindAsync(id);
            if (text != null)
            {
                _context.Texts.Remove(text);
            }

            await _context.SaveChangesAsync();
            return RedirectToAction(nameof(Index));
        }

        private bool TextExists(int? id)
        {
            return _context.Texts.Any(e => e.TextId == id);
        }

        private IQueryable<Text> PublicTexts() => _context.Texts.AsNoTracking()
            .Where(t => t.Active && t.Category != null && t.Category.Active);

        // Szacunkowy czas czytania zwykłego tekstu (200 słów na minutę).
        private static int CalculateReadingTime(string content)
        {
            int wordCount = content.Split((char[]?)null,
                StringSplitOptions.RemoveEmptyEntries).Length;

            return (int)Math.Ceiling(wordCount / 200.0);
        }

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
