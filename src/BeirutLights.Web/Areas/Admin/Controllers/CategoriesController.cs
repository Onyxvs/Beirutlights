using BeirutLights.Web.Areas.Admin.Models;
using BeirutLights.Web.Data;
using BeirutLights.Web.Services;
using BeirutLights.Web.Services.Admin;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace BeirutLights.Web.Areas.Admin.Controllers;

[Route("admin/categories")]
[Authorize(Policy = StaffRoles.CanManageCatalog)]
public sealed class CategoriesController(StoreDbContext db, IMemoryCache cache, AuditLog audit) : AdminControllerBase
{
    [HttpGet("")]
    public async Task<IActionResult> Index(CancellationToken ct)
    {
        Title("الفئات");
        var list = await db.Categories.AsNoTracking().OrderBy(c => c.SortOrder).ThenBy(c => c.Name)
            .Select(c => new CategoryListItem(c, c.Products.Count)).ToListAsync(ct);
        return View(list);
    }

    [HttpGet("new")]
    public IActionResult New()
    {
        Title("فئة جديدة");
        return View("Form", (new CategoryInput(), (int?)null));
    }

    [HttpPost("new")]
    public async Task<IActionResult> Create(CategoryInput input, CancellationToken ct)
    {
        Title("فئة جديدة");
        if (!await ValidateAsync(input, null, ct)) return View("Form", (input, (int?)null));
        var category = new CategoryEntity { Name = "", Slug = "" };
        Apply(category, input);
        db.Categories.Add(category);
        await db.SaveChangesAsync(ct);
        await audit.WriteAsync("category.create", "Category", category.Id, category.Name, ct);
        DbCatalogService.Invalidate(cache);
        Flash("تمت إضافة الفئة.");
        return RedirectToAction(nameof(Index));
    }

    [HttpGet("{id:int}")]
    public async Task<IActionResult> Edit(int id, CancellationToken ct)
    {
        var c = await db.Categories.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct);
        if (c is null) return NotFound();
        Title(c.Name);
        return View("Form", (new CategoryInput { Name = c.Name, Slug = c.Slug, Description = c.Description, IsVisible = c.IsVisible, SortOrder = c.SortOrder }, (int?)id));
    }

    [HttpPost("{id:int}")]
    public async Task<IActionResult> Update(int id, CategoryInput input, CancellationToken ct)
    {
        var c = await db.Categories.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (c is null) return NotFound();
        Title(c.Name);
        if (!await ValidateAsync(input, id, ct)) return View("Form", (input, (int?)id));
        Apply(c, input);
        audit.Add("category.update", "Category", c.Id, c.Name);
        await db.SaveChangesAsync(ct);
        DbCatalogService.Invalidate(cache);
        Flash("تم حفظ الفئة.");
        return RedirectToAction(nameof(Index));
    }

    [HttpPost("{id:int}/delete")]
    public async Task<IActionResult> Delete(int id, CancellationToken ct)
    {
        var c = await db.Categories.Include(x => x.Products).FirstOrDefaultAsync(x => x.Id == id, ct);
        if (c is null) return NotFound();
        if (c.Products.Count > 0)
        {
            Flash($"لا يمكن حذف «{c.Name}» لأن فيها {c.Products.Count} منتجات. انقل المنتجات أو أخفِ الفئة.", ok: false);
            return RedirectToAction(nameof(Index));
        }
        db.Categories.Remove(c);
        audit.Add("category.delete", "Category", c.Id, c.Name);
        await db.SaveChangesAsync(ct);
        DbCatalogService.Invalidate(cache);
        Flash("تم حذف الفئة.");
        return RedirectToAction(nameof(Index));
    }

    private async Task<bool> ValidateAsync(CategoryInput input, int? id, CancellationToken ct)
    {
        input.Slug = ProductsController.Slugify(string.IsNullOrWhiteSpace(input.Slug) ? input.Name : input.Slug);
        if (input.Slug.Length == 0) ModelState.AddModelError(nameof(input.Slug), "أدخل رابطًا صالحًا.");
        else if (await db.Categories.AnyAsync(c => c.Slug == input.Slug && c.Id != id, ct))
            ModelState.AddModelError(nameof(input.Slug), "توجد فئة أخرى بنفس الرابط.");
        return ModelState.IsValid;
    }

    private static void Apply(CategoryEntity c, CategoryInput i)
    {
        c.Name = i.Name.Trim();
        c.Slug = i.Slug!;
        c.Description = string.IsNullOrWhiteSpace(i.Description) ? null : i.Description.Trim();
        c.IsVisible = i.IsVisible;
        c.SortOrder = i.SortOrder;
        c.UpdatedAt = DateTime.UtcNow;
    }
}
