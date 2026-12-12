using LabSolos_Server_DotNet8.Data.Context;
using LabSolos_Server_DotNet8.Enums;
using LabSolos_Server_DotNet8.Models;
using LabSolos_Server_DotNet8.Services.Security;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace Tests.EncodingRegression;

public sealed class PasswordResetRecipientNameTests
{
    private const string Email = "sem-nome@example.org";

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task UserWithoutNameIsGreetedWithReadableFallbackName(string fullName)
    {
        await using var context = CreateContext();
        context.Usuarios.Add(CreateUser(fullName));
        await context.SaveChangesAsync();
        var service = CreateService(context);

        var result = await service.RequestPasswordResetAsync(Email);

        Assert.Equal(Email, result.RecipientEmail);
        Assert.Equal("Usuário", result.RecipientName);
    }

    [Fact]
    public async Task UserWithNameIsGreetedByFirstName()
    {
        await using var context = CreateContext();
        context.Usuarios.Add(CreateUser("Joana da Silva"));
        await context.SaveChangesAsync();
        var service = CreateService(context);

        var result = await service.RequestPasswordResetAsync(Email);

        Assert.Equal("Joana", result.RecipientName);
    }

    private static AppDbContext CreateContext() =>
        new(new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString("N"))
            .Options);

    private static CredentialService CreateService(AppDbContext context) =>
        new(
            context,
            Mock.Of<IPasswordPolicy>(),
            Mock.Of<IPasswordHasher<Usuario>>(),
            new CredentialTelemetry(NullLogger<CredentialTelemetry>.Instance));

    private static Usuario CreateUser(string fullName) => new()
    {
        NomeCompleto = fullName,
        Email = Email,
        SenhaHash = "hash",
        NivelUsuario = NivelUsuario.Administrador,
        TipoUsuario = TipoUsuario.Administrador,
        Status = StatusUsuario.Habilitado
    };
}
