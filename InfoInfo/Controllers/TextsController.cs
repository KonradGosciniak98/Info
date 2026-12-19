using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using InfoInfo.Data;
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
            int PageNumber = 1,
            CancellationToken cancellationToken = default)
        {
            // Zapytanie wybierające publiczne artykuły
            var query = PublicTexts();

            // Utworzenie modelu widoku
            var model = new TextIndexViewModel();
            var paging = model.TextList;

            // Obliczenie liczby wszystkich artykułów
            paging.TextCount = await query.CountAsync(cancellationToken);

            // Ustalenie dopuszczalnego numeru strony
            paging.PageNumber = Math.Clamp(
                PageNumber,
                1,
                Math.Max(1, paging.PageCount));

            // Pobranie artykułów na wybraną stronę
            model.Texts = await query
                .Include(t => t.Category)
                .Include(t => t.Author)
                .OrderByDescending(t => t.AddedDate)
                .ThenByDescending(t => t.TextId)
                .Skip((paging.PageNumber - 1) * paging.PageSize)
                .Take(paging.PageSize)
                .ToListAsync(cancellationToken);

            // Przekazanie danych do widoku
            return View(model);
        }

        // GET: Texts/List
        public async Task<IActionResult> List(CancellationToken cancellationToken)
        {
            var texts = await PublicTexts()
                .Include(t => t.Category)
                .Include(t => t.Author)
                .OrderByDescending(t => t.AddedDate)
                .ThenByDescending(t => t.TextId)
                .ToListAsync(cancellationToken);

            return View(texts);
        }

        // GET: Texts/Details/5
        public async Task<IActionResult> Details(int? id, CancellationToken cancellationToken)
        {
            if (id is null || id <= 0)
                return NotFound();

            var text = await _context.Texts.AsNoTracking()
                .Include(t => t.Category)
                .Include(t => t.Author)
                .FirstOrDefaultAsync(t => t.TextId == id.Value, cancellationToken);

            if (text is null || (!IsPublic(text) && !CanEdit(text)))
                return NotFound();

            ViewData["IsPublic"] = IsPublic(text);
            return View(text);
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
