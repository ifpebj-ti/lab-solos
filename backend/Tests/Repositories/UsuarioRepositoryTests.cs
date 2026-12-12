using LabSolos_Server_DotNet8.Data.Context;
using LabSolos_Server_DotNet8.Enums;
using LabSolos_Server_DotNet8.Models;
using LabSolos_Server_DotNet8.Repositories;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace Tests.Repositories;

/// <summary>
/// Caracteriza o repositório legado de usuários. O comportamento coberto (hash de senha, escolha do
/// tipo concreto e consultas simples) não depende do provedor, então o banco em memória basta.
/// </summary>
public sealed class UsuarioRepositoryTests
{
    private const string Password = "Synthetic repository password 2026!";

    [Fact]
    public async Task AddAsyncStoresAdministratorWithHashedPasswordThatValidatesOnlyWithTheRightSecret()
    {
        await using var context = CreateContext();
        var repository = CreateRepository(context);

        await repository.AddAsync(NewUser(TipoUsuario.Administrador, "admin@example.test"));

        var stored = Assert.IsType<Administrador>(await context.Usuarios.SingleAsync());
        Assert.NotEqual(Password, stored.SenhaHash);
        Assert.Equal(TipoUsuario.Administrador, stored.TipoUsuario);
        Assert.Same(stored, await repository.ValidarUsuarioAsync("admin@example.test", Password));
        Assert.Null(await repository.ValidarUsuarioAsync("admin@example.test", "wrong password"));
        Assert.Null(await repository.ValidarUsuarioAsync("missing@example.test", Password));
    }

    [Fact]
    public async Task AddAsyncStoresAcademicWithInstitutionalFields()
    {
        await using var context = CreateContext();
        var repository = CreateRepository(context);
        var academic = new Academico
        {
            NomeCompleto = "Synthetic Academic",
            Email = "academic@example.test",
            SenhaHash = Password,
            TipoUsuario = TipoUsuario.Academico,
            NivelUsuario = NivelUsuario.Mentor,
            Status = StatusUsuario.Habilitado,
            Instituicao = "Synthetic University",
            Cidade = "Synthetic City",
            Curso = "Synthetic Course"
        };

        await repository.AddAsync(academic);

        var stored = Assert.IsType<Academico>(await context.Usuarios.SingleAsync());
        Assert.Equal("Synthetic University", stored.Instituicao);
        Assert.Equal("Synthetic City", stored.Cidade);
        Assert.Equal("Synthetic Course", stored.Curso);
        Assert.Equal(NivelUsuario.Mentor, stored.NivelUsuario);
        Assert.True(stored.VerificarSenha(Password));
    }

    [Fact]
    public async Task AddAsyncStoresCommonUserAsTheBaseEntity()
    {
        await using var context = CreateContext();
        var repository = CreateRepository(context);
        var user = NewUser(TipoUsuario.Comum, "common@example.test");

        await repository.AddAsync(user);

        var stored = await context.Usuarios.SingleAsync();
        Assert.Same(user, stored);
        Assert.True(stored.VerificarSenha(Password));
    }

    [Fact]
    public async Task AddAsyncRejectsUnknownUserTypeWithoutSaving()
    {
        await using var context = CreateContext();
        var repository = CreateRepository(context);

        await Assert.ThrowsAsync<ArgumentException>(
            () => repository.AddAsync(NewUser((TipoUsuario)99, "unknown@example.test")));

        Assert.Empty(await context.Usuarios.ToListAsync());
    }

    [Fact]
    public async Task ReadOperationsReturnStoredUsersOrNullWhenAbsent()
    {
        await using var context = CreateContext();
        var repository = CreateRepository(context);
        var user = NewUser(TipoUsuario.Comum, "reader@example.test");
        await repository.AddAsync(user);

        Assert.Same(user, Assert.Single(await repository.GetAllAsync()));
        Assert.Same(user, await repository.GetByIdAsync(user.Id));
        Assert.Null(await repository.GetByIdAsync(user.Id + 1000));
        Assert.Same(user, await repository.GetByEmailAsync("reader@example.test"));
        Assert.Null(await repository.GetByEmailAsync("absent@example.test"));
    }

    [Fact]
    public async Task UpdateAndDeletePersistChangesAndIgnoreMissingUsers()
    {
        await using var context = CreateContext();
        var repository = CreateRepository(context);
        var user = NewUser(TipoUsuario.Comum, "mutable@example.test");
        await repository.AddAsync(user);

        user.Telefone = "+55 00 0000-0000";
        await repository.UpdateAsync(user);
        context.ChangeTracker.Clear();
        Assert.Equal("+55 00 0000-0000", (await context.Usuarios.SingleAsync()).Telefone);

        await repository.DeleteAsync(user.Id + 1000);
        Assert.Single(await context.Usuarios.ToListAsync());

        await repository.DeleteAsync(user.Id);
        Assert.Empty(await context.Usuarios.ToListAsync());
    }

    private static AppDbContext CreateContext() => new(new DbContextOptionsBuilder<AppDbContext>()
        .UseInMemoryDatabase($"usuario-repository-{Guid.NewGuid():N}")
        .Options);

    private static UsuarioRepository CreateRepository(AppDbContext context) =>
        new(context, NullLogger<UsuarioRepository>.Instance);

    private static Usuario NewUser(TipoUsuario type, string email) => new()
    {
        NomeCompleto = "Synthetic Repository User",
        Email = email,
        SenhaHash = Password,
        TipoUsuario = type,
        NivelUsuario = NivelUsuario.Comum,
        Status = StatusUsuario.Habilitado
    };
}
