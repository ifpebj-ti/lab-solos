using System.Security.Claims;
using AutoMapper;
using LabSolos_Server_DotNet8.Data.Context;
using LabSolos_Server_DotNet8.DTOs.Usuarios;
using LabSolos_Server_DotNet8.Models;
using LabSolos_Server_DotNet8.Services.Security;
using Microsoft.AspNetCore.JsonPatch;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Moq;

namespace Tests.Services;

public sealed class UserProfileUpdateServiceGuardTests
{
    [Fact]
    public async Task UpdateRequiresPrincipalBeforeCheckingStorage()
    {
        await using var context = CreateContext();
        var service = CreateService(context);
        var patch = new JsonPatchDocument<UsuarioDTOPatchRequest>();

        var exception = await Assert.ThrowsAsync<ArgumentNullException>(() =>
            service.UpdateAsync(42, null!, patch));

        Assert.Equal("principal", exception.ParamName);
        Assert.Empty(context.ChangeTracker.Entries());
    }

    [Fact]
    public async Task UpdateRequiresPatchBeforeCheckingStorage()
    {
        await using var context = CreateContext();
        var service = CreateService(context);
        var principal = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim(ClaimTypes.NameIdentifier, "42")], "test"));

        var exception = await Assert.ThrowsAsync<ArgumentNullException>(() =>
            service.UpdateAsync(42, principal, null!));

        Assert.Equal("patch", exception.ParamName);
        Assert.Empty(context.ChangeTracker.Entries());
    }

    private static AppDbContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString("N"))
            .Options;
        return new AppDbContext(options);
    }

    private static UserProfileUpdateService CreateService(AppDbContext context) => new(
        context,
        Mock.Of<IMapper>(),
        Mock.Of<IPasswordHasher<Usuario>>(),
        new AdminContinuityGuard(context));
}
