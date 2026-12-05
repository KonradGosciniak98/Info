
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using InfoInfo.Models;
using InfoInfo.Data;

public class TextsController : Controller
{
    private readonly ApplicationDbContext _context;

    public TextsController(ApplicationDbContext context)
    {
        _context = context;
    }

    // GET: TEXTS
    public async Task<IActionResult> Index()    
    {
        return View(await _context.Texts.ToListAsync());
    }

    // GET: TEXTS/Details/5
    public async Task<IActionResult> Details(int? textid)
    {
        if (textid == null)
        {
            return NotFound();
        }

        var text = await _context.Texts
            .FirstOrDefaultAsync(m => m.TextId == textid);
        if (text == null)
        {
            return NotFound();
        }

        return View(text);
    }

    // GET: TEXTS/Create
    public IActionResult Create()
    {
        return View();
    }

    // POST: TEXTS/Create
    // To protect from overposting attacks, enable the specific properties you want to bind to.
    // For more details, see http://go.microsoft.com/fwlink/?LinkId=317598.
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

    // GET: TEXTS/Edit/5
    public async Task<IActionResult> Edit(int? textid)
    {
        if (textid == null)
        {
            return NotFound();
        }

        var text = await _context.Texts.FindAsync(textid);
        if (text == null)
        {
            return NotFound();
        }
        return View(text);
    }

    // POST: TEXTS/Edit/5
    // To protect from overposting attacks, enable the specific properties you want to bind to.
    // For more details, see http://go.microsoft.com/fwlink/?LinkId=317598.
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(int? textid, [Bind("TextId,Title,Summary,Keywords,Content,Graphic,Active,AddedDate,CategoryId,Category,UserId,Author,Opinions")] Text text)
    {
        if (textid != text.TextId)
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

    // GET: TEXTS/Delete/5
    public async Task<IActionResult> Delete(int? textid)
    {
        if (textid == null)
        {
            return NotFound();
        }

        var text = await _context.Texts
            .FirstOrDefaultAsync(m => m.TextId == textid);
        if (text == null)
        {
            return NotFound();
        }

        return View(text);
    }

    // POST: TEXTS/Delete/5
    [HttpPost, ActionName("Delete")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> DeleteConfirmed(int? textid)
    {
        var text = await _context.Texts.FindAsync(textid);
        if (text != null)
        {
            _context.Texts.Remove(text);
        }

        await _context.SaveChangesAsync();
        return RedirectToAction(nameof(Index));
    }

    private bool TextExists(int? textid)
    {
        return _context.Texts.Any(e => e.TextId == textid);
    }
}
