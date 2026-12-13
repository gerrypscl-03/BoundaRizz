using BoundaRizz.Web.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;

namespace BoundaRizz.Web.Controllers;

public abstract class AppController : Controller
{
    protected void Done(string message) => TempData["Ok"] = message;
    protected void Fail(string message) => TempData["Error"] = message;

    /// <summary>Saves, turning a constraint violation or database error into a message instead of a crash.</summary>
    protected async Task<bool> TrySaveAsync(DbContext db, string conflict)
    {
        try
        {
            await db.SaveChangesAsync();
            return true;
        }
        catch (DbUpdateException e)
        {
            HttpContext.RequestServices.GetRequiredService<ILogger<AppController>>().LogWarning(e, "Save failed");
            db.ChangeTracker.Clear();
            ModelState.AddModelError("", conflict);
            Fail(conflict);
            return false;
        }
    }

    protected static List<SelectListItem> Options(IEnumerable<(int Id, string Text)> items) =>
        items.Select(i => new SelectListItem(i.Text, i.Id.ToString())).ToList();
}
