using DineFlow.Areas.Staff.Models;
using DineFlow.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace DineFlow.Areas.Staff.Controllers;

[Area("Staff"), Authorize(Roles="Owner"), AutoValidateAntiforgeryToken]
public class CatalogController(PortalDb db) : Controller
{
    [HttpGet]
    public async Task<IActionResult> Index(int? branchId)
    {
        var branches = await db.Branches.Where(b => b.IsActive).OrderBy(b => b.Name).ToListAsync();
        branchId ??= branches.FirstOrDefault()?.Id;
        if (branchId.HasValue && branches.All(b => b.Id != branchId)) return NotFound();
        var hidden = await db.BranchHiddenProducts.Where(h => h.BranchId == branchId).Select(h => h.ProductId).ToListAsync();
        return View(new CatalogList(await db.Products.AsNoTracking().OrderBy(p=>p.NameEn).ToListAsync(), branches, branchId, hidden.ToHashSet()));
    }
    [HttpGet] public IActionResult Create() => View(new ProductFormVm());
    [HttpPost] public async Task<IActionResult> Create(ProductFormVm model)
    {
        if (!Valid(model)) return View(model);
        var product = new CatalogProduct();
        model.Apply(product);
        db.Products.Add(product);
        await db.SaveChangesAsync();
        return Done("Product added.");
    }
    [HttpGet] public async Task<IActionResult> Edit(string id) =>
        await db.Products.FindAsync(id) is CatalogProduct p ? View(ProductFormVm.From(p)) : NotFound();
    [HttpPost] public async Task<IActionResult> Edit(string id, ProductFormVm model)
    {
        var product = await db.Products.FindAsync(id);
        if (product is null) return NotFound();
        if (!Valid(model)) return View(model);
        model.Apply(product);
        await db.SaveChangesAsync();
        return Done("Product updated.");
    }
    bool Valid(ProductFormVm model)
    {
        if (!ProductFormVm.Categories.Contains(model.CategoryCode))
            ModelState.AddModelError(nameof(model.CategoryCode),"Choose a catalog category.");
        if (decimal.Round(model.PriceMyr,2) != model.PriceMyr)
            ModelState.AddModelError(nameof(model.PriceMyr),"Enter a price with at most two decimal places.");
        return ModelState.IsValid;
    }
    [HttpGet] public async Task<IActionResult> Delete(string id) =>
        await db.Products.FindAsync(id) is CatalogProduct p ? View(p) : NotFound();
    [HttpPost, ActionName("Delete")] public async Task<IActionResult> DeleteConfirmed(string id)
    {
        var p = await db.Products.FindAsync(id);
        if (p is null) return NotFound();
        if (await db.OrderLines.AnyAsync(l=>l.ProductId==id)) return Done("Previously ordered. Hide this product instead.");
        db.Products.Remove(p);
        try { await db.SaveChangesAsync(); }
        catch (DbUpdateException e) when (e.InnerException is Microsoft.Data.SqlClient.SqlException { Number:547 })
        { return Done("Previously ordered. Hide this product instead."); }
        return Done("Product deleted.");
    }
    [HttpPost] public async Task<IActionResult> SetVisibility(string id, int branchId, bool? visible)
    {
        if (!ModelState.IsValid || visible is null) return BadRequest();
        if (!await db.Branches.AnyAsync(b=>b.Id==branchId && b.IsActive) || !await db.Products.AnyAsync(p=>p.Id==id)) return NotFound();
        if (visible.Value)
            await db.BranchHiddenProducts.Where(h=>h.BranchId==branchId && h.ProductId==id).ExecuteDeleteAsync();
        else
            await db.Database.ExecuteSqlInterpolatedAsync($"INSERT INTO BranchHiddenProducts(BranchId,ProductId) SELECT {branchId},{id} WHERE NOT EXISTS (SELECT 1 FROM BranchHiddenProducts WITH (UPDLOCK,HOLDLOCK) WHERE BranchId={branchId} AND ProductId={id})");
        TempData["Info"] = visible.Value ? "Product shown." : "Product hidden.";
        return RedirectToAction(nameof(Index),new {branchId});
    }
    IActionResult Done(string message)
    {
        TempData["Info"] = message;
        return RedirectToAction(nameof(Index));
    }
}
