using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace BoundaRizz.Web.Controllers;

[AllowAnonymous, IgnoreAntiforgeryToken]
public class HomeController : Controller
{
    public IActionResult Error() => View("Message", "Something went wrong. Nothing was saved. Please go back and try again.");

    public IActionResult Status(int id) => View("Message", id switch
    {
        404 => "That page or record does not exist, or it belongs to another account.",
        400 => "The request could not be verified. Reload the page and try again.",
        _ => $"The request failed (error {id})."
    });
}
