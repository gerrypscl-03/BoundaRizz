using BoundaRizz.Web.Data;
using BoundaRizz.Web.Models;
using BoundaRizz.Web.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;

namespace BoundaRizz.Web.Controllers;

[AllowAnonymous]
public class AccountController(UserManager<ApplicationUser> users, SignInManager<ApplicationUser> signIn,
    EmailSender mail, ILogger<AccountController> log) : Controller
{
    private const string ResetPurpose = "ResetPassword";

    [HttpGet] public IActionResult Register() => View(new RegisterInput());

    [HttpPost]
    public async Task<IActionResult> Register(RegisterInput input)
    {
        if (!ModelState.IsValid) return View(input);
        var user = new ApplicationUser { UserName = input.Email, Email = input.Email, FleetName = input.FleetName.Trim() };
        var result = await users.CreateAsync(user, input.Password);
        if (!result.Succeeded)
        {
            foreach (var e in result.Errors.Where(e => e.Code != "DuplicateUserName")) ModelState.AddModelError("", e.Description);
            return View(input);
        }
        await signIn.SignInAsync(user, isPersistent: false);
        return RedirectToAction("Index", "Dashboard");
    }

    [HttpGet] public IActionResult Login(string? returnUrl = null)
    {
        ViewData["ReturnUrl"] = returnUrl;
        return View(new LoginInput());
    }

    [HttpPost]
    public async Task<IActionResult> Login(LoginInput input, string? returnUrl = null)
    {
        ViewData["ReturnUrl"] = returnUrl;
        if (!ModelState.IsValid) return View(input);
        var result = await signIn.PasswordSignInAsync(input.Email, input.Password, input.RememberMe, lockoutOnFailure: true);
        if (result.Succeeded)
            return Url.IsLocalUrl(returnUrl) ? LocalRedirect(returnUrl!) : RedirectToAction("Index", "Dashboard");
        ModelState.AddModelError("", result.IsLockedOut
            ? "Too many failed attempts. Try again in a few minutes." : "Wrong email or password.");
        return View(input);
    }

    [HttpGet] public IActionResult ForgotPassword() => View(new ForgotPasswordInput());

    [HttpPost]
    public async Task<IActionResult> ForgotPassword(ForgotPasswordInput input)
    {
        if (!ModelState.IsValid) return View(input);
        if (!mail.IsConfigured)
        {
            ModelState.AddModelError("", "Password reset email is not set up yet. Add the Gmail address and app password to the site settings.");
            return View(input);
        }
        var user = await users.FindByEmailAsync(input.Email);
        if (user is not null)
        {
            try
            {
                var code = await users.GenerateUserTokenAsync(user, TokenOptions.DefaultEmailProvider, ResetPurpose);
                await mail.SendResetCodeAsync(user.Email!, code);
            }
            catch (Exception e) { log.LogError(e, "Could not send the password reset email."); }
        }
        // Same answer whether or not the account exists, so the form can't be used to find out who is registered.
        TempData["Notice"] = "If that email has an account, a 6-digit code is on its way. It only works for a few minutes.";
        return RedirectToAction(nameof(ResetPassword), new { email = input.Email });
    }

    [HttpGet] public IActionResult ResetPassword(string? email = null) => View(new ResetPasswordInput { Email = email ?? "" });

    [HttpPost]
    public async Task<IActionResult> ResetPassword(ResetPasswordInput input)
    {
        if (!ModelState.IsValid) return View(input);
        var user = await users.FindByEmailAsync(input.Email);
        if (user is null)
        {
            ModelState.AddModelError("", "That code is wrong or has expired.");
            return View(input);
        }
        if (await users.IsLockedOutAsync(user))
        {
            ModelState.AddModelError("", "Too many failed attempts. Try again in a few minutes.");
            return View(input);
        }
        if (!await users.VerifyUserTokenAsync(user, TokenOptions.DefaultEmailProvider, ResetPurpose, input.Code.Trim()))
        {
            await users.AccessFailedAsync(user); // counts toward the same lockout as wrong passwords, so codes can't be guessed
            ModelState.AddModelError("", "That code is wrong or has expired.");
            return View(input);
        }
        var result = await users.ResetPasswordAsync(user, await users.GeneratePasswordResetTokenAsync(user), input.Password);
        if (!result.Succeeded)
        {
            foreach (var e in result.Errors) ModelState.AddModelError("", e.Description);
            return View(input);
        }
        await users.ResetAccessFailedCountAsync(user);
        TempData["Notice"] = "Password changed. Log in with your new password.";
        return RedirectToAction(nameof(Login));
    }

    [HttpPost]
    public async Task<IActionResult> Logout()
    {
        await signIn.SignOutAsync();
        return RedirectToAction(nameof(Login));
    }
}
