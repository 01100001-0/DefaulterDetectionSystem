using DefaulterDetectionSystem.Models;
using DefaulterDetectionSystem.Services;
using Microsoft.AspNetCore.Identity;

namespace DefaulterDetectionSystem.Tests.Integration;

[TestClass]
public sealed class AccountFlowTests
{
    private static AccountService Service => new(TestDb.Users, new PasswordHasher<ProjectUser>());

    private static async Task<(Actor Actor, string Email)> StaffWithPasswordAsync(string password)
    {
        var actor = await TestDb.CreateStaffAsync(ProjectRoles.SupportAgent);
        var hash = new PasswordHasher<ProjectUser>().HashPassword(new ProjectUser(), password);
        await TestDb.ScalarAsync<object>("UPDATE project_users SET password_hash = $1 WHERE id = $2", hash, actor.UserId);
        return (actor, await TestDb.ScalarAsync<string>("SELECT email FROM project_users WHERE id = $1", actor.UserId));
    }

    [TestMethod]
    public async Task Change_password_requires_current_password_and_replaces_the_old_one()
    {
        var (actor, email) = await StaffWithPasswordAsync("OldSecret1!");
        Assert.IsNull(await Service.ChangePasswordAsync(actor, "wrong-password", "NewSecret1!", "NewSecret1!"));
        await Assert.ThrowsExactlyAsync<ArgumentException>(() => Service.ChangePasswordAsync(actor, "OldSecret1!", "short", "short"));

        var before = (await TestDb.Users.FindByIdAsync(actor.UserId, default))!.UpdatedDate;
        var updated = await Service.ChangePasswordAsync(actor, "OldSecret1!", "NewSecret1!", "NewSecret1!");
        Assert.IsNotNull(updated);
        Assert.AreNotEqual(before, updated.UpdatedDate, "A new account version signs out other sessions.");
        Assert.IsNull(await Service.LoginAsync(new LoginInput { Email = email, Password = "OldSecret1!" }));
        Assert.IsNotNull(await Service.LoginAsync(new LoginInput { Email = email, Password = "NewSecret1!" }));
    }

    [TestMethod]
    public async Task Five_wrong_passwords_lock_the_account_even_for_the_right_password()
    {
        var (_, email) = await StaffWithPasswordAsync("RightSecret1!");
        for (var i = 0; i < 5; i++) Assert.IsNull(await Service.LoginAsync(new LoginInput { Email = email, Password = "WrongSecret" }));
        Assert.IsNull(await Service.LoginAsync(new LoginInput { Email = email, Password = "RightSecret1!" }), "Locked for 15 minutes.");
    }

    [TestMethod]
    public async Task Deactivated_account_cannot_sign_in()
    {
        var (actor, email) = await StaffWithPasswordAsync("RightSecret1!");
        await TestDb.ScalarAsync<object>("UPDATE project_users SET is_active = false WHERE id = $1", actor.UserId);
        Assert.IsNull(await Service.LoginAsync(new LoginInput { Email = email, Password = "RightSecret1!" }));
    }
}
