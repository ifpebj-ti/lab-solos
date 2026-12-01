using System.Security.Claims;
using AutoMapper;
using Core.DTOs.Mappings;
using LabSolos_Server_DotNet8.Controllers;
using LabSolos_Server_DotNet8.Data.Context;
using LabSolos_Server_DotNet8.Enums;
using LabSolos_Server_DotNet8.Models;
using LabSolos_Server_DotNet8.Repositories;
using LabSolos_Server_DotNet8.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Logging;
using Moq;

namespace Tests.Controllers;

public sealed class EmprestimosControllerReadTests
{
    private static readonly DateTime SyntheticDate = new(2026, 11, 30, 12, 0, 0, DateTimeKind.Utc);
    private static readonly int[] AdministratorLoanIds = [10, 11];
    private static readonly int[] BorrowerRequestedLoanIds = [20];

    [Fact]
    public async Task UserLoanLookupHidesUnknownUsersAndReturnsTheirRequestedAndApprovedLoans()
    {
        await using var context = CreateContext();
        var user = User(1, NivelUsuario.Administrador);
        var requesterLoan = Loan(10, user, approverId: 2);
        var approverLoan = Loan(11, User(3, NivelUsuario.Mentor), approverId: user.Id);
        context.Usuarios.AddRange(user, requesterLoan.Solicitante, User(2, NivelUsuario.Administrador));
        context.Emprestimos.AddRange(requesterLoan, approverLoan);
        await context.SaveChangesAsync();
        var controller = CreateController(context, Principal(user.Id, NivelUsuario.Administrador));

        var missing = await controller.ObterEmprestimosUsuario(404);
        var result = await controller.ObterEmprestimosUsuario(user.Id);

        Assert.IsType<NotFoundObjectResult>(missing);
        var ok = Assert.IsType<OkObjectResult>(result);
        var loans = Assert.IsType<IEnumerable<LabSolos_Server_DotNet8.DTOs.Emprestimos.EmprestimoAcompanhamentoDTO>>(ok.Value, exactMatch: false);
        Assert.Equal(AdministratorLoanIds, loans.Select(item => item.Id).Order().ToArray());
    }

    [Fact]
    public async Task RequestedLoanLookupReturnsOnlyRequestedLoansForVisibleUser()
    {
        await using var context = CreateContext();
        var borrower = User(1, NivelUsuario.Mentor);
        context.Usuarios.AddRange(borrower, User(2, NivelUsuario.Administrador));
        context.Emprestimos.AddRange(
            Loan(20, borrower, approverId: 2),
            Loan(21, User(3, NivelUsuario.Mentor), approverId: borrower.Id));
        await context.SaveChangesAsync();
        var controller = CreateController(context, Principal(borrower.Id, NivelUsuario.Administrador));

        var result = await controller.ObterEmprestimosSolicitadosUsuario(borrower.Id);

        var ok = Assert.IsType<OkObjectResult>(result);
        var loans = Assert.IsType<IEnumerable<LabSolos_Server_DotNet8.DTOs.Emprestimos.EmprestimoAcompanhamentoDTO>>(ok.Value, exactMatch: false);
        Assert.Equal(BorrowerRequestedLoanIds, loans.Select(item => item.Id).ToArray());
    }

    [Fact]
    public async Task ApprovedLookupRequiresVisibleIdentityAndExistingUser()
    {
        await using var context = CreateContext();
        var mentor = User(1, NivelUsuario.Mentor);
        var loan = Loan(30, mentor, approverId: mentor.Id);
        context.Usuarios.Add(mentor);
        context.Emprestimos.Add(loan);
        await context.SaveChangesAsync();

        var unrelated = CreateController(context, Principal(2, NivelUsuario.Mentorado));
        Assert.IsType<NotFoundObjectResult>(await unrelated.ObterEmprestimosAprovadosUsuario(mentor.Id));

        var administrator = CreateController(context, Principal(2, NivelUsuario.Administrador));
        Assert.IsType<NotFoundObjectResult>(await administrator.ObterEmprestimosAprovadosUsuario(404));

        var mentorController = CreateController(context, Principal(mentor.Id, NivelUsuario.Mentorado));
        var result = await mentorController.ObterEmprestimosAprovadosUsuario(mentor.Id);
        var ok = Assert.IsType<OkObjectResult>(result);
        var loans = Assert.IsType<IEnumerable<LabSolos_Server_DotNet8.DTOs.Emprestimos.EmprestimoAcompanhamentoDTO>>(ok.Value, exactMatch: false);
        Assert.Equal(new[] { loan.Id }, loans.Select(item => item.Id).ToArray());
    }

    [Fact]
    public async Task LoanDetailsAndAdministratorListingReturnProjectedResults()
    {
        await using var context = CreateContext();
        var admin = User(1, NivelUsuario.Administrador);
        var loan = Loan(40, admin);
        context.Usuarios.Add(admin);
        context.Emprestimos.Add(loan);
        await context.SaveChangesAsync();
        var controller = CreateController(context, Principal(admin.Id, NivelUsuario.Administrador));

        Assert.IsType<NotFoundObjectResult>(await controller.ObterEmprestimoPeloId(404));
        var byId = Assert.IsType<OkObjectResult>(await controller.ObterEmprestimoPeloId(loan.Id));
        Assert.Equal(loan.Id,
            Assert.IsType<LabSolos_Server_DotNet8.DTOs.Emprestimos.EmprestimoAcompanhamentoDTO>(byId.Value).Id);

        var all = Assert.IsType<OkObjectResult>(await controller.ObterTodosEmprestimosAsync());
        var loans = Assert.IsType<IEnumerable<LabSolos_Server_DotNet8.DTOs.Emprestimos.EmprestimoAcompanhamentoDTO>>(all.Value, exactMatch: false);
        Assert.Equal(new[] { loan.Id }, loans.Select(item => item.Id).ToArray());
    }

    private static EmprestimosController CreateController(AppDbContext context, ClaimsPrincipal principal)
    {
        var mapperConfiguration = new MapperConfiguration(
            configuration => configuration.AddProfile<EmprestimoMappingProfile>(),
            NullLoggerFactory.Instance);
        return new EmprestimosController(
            Mock.Of<IUnitOfWork>(),
            mapperConfiguration.CreateMapper(),
            Mock.Of<INotificacaoService>(),
            TimeProvider.System,
            context)
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext { User = principal }
            }
        };
    }

    private static AppDbContext CreateContext() => new(
        new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase($"EmprestimosControllerReadTests-{Guid.NewGuid():N}")
            .Options);

    private static ClaimsPrincipal Principal(int userId, NivelUsuario level) => new(
        new ClaimsIdentity(
        [
            new Claim(ClaimTypes.NameIdentifier, userId.ToString(System.Globalization.CultureInfo.InvariantCulture)),
            new Claim(ClaimTypes.Role, level.ToString())
        ], "synthetic"));

    private static Usuario User(int id, NivelUsuario level) => new()
    {
        Id = id,
        NomeCompleto = $"Usuário sintético {id}",
        Email = $"loans-{id}@example.test",
        SenhaHash = "synthetic-hash",
        NivelUsuario = level,
        Status = StatusUsuario.Habilitado
    };

    private static Emprestimo Loan(int id, Usuario requester, int? approverId = null) => new()
    {
        Id = id,
        DataRealizacao = SyntheticDate,
        Status = StatusEmprestimo.Aprovado,
        SolicitanteId = requester.Id,
        Solicitante = requester,
        AprovadorId = approverId,
        Produtos = []
    };
}
