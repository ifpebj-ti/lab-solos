using System.Reflection;
using LabSolos_Server_DotNet8.Services;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Tests.Services;

public sealed class LoanReturnServiceExceptionFilterTests
{
    private const string MovementConstraint = "UX_MovimentacoesEstoque_Emprestimo_Produto_Tipo";
    private const string AuditConstraint = "UX_LogsAuditoria_DevolucaoEmprestimo_Recurso";

    [Theory]
    [InlineData(PostgresErrorCodes.UniqueViolation, MovementConstraint, true)]
    [InlineData(PostgresErrorCodes.UniqueViolation, AuditConstraint, true)]
    [InlineData(PostgresErrorCodes.UniqueViolation, "UX_Other", false)]
    [InlineData(PostgresErrorCodes.DeadlockDetected, MovementConstraint, false)]
    [InlineData(PostgresErrorCodes.UniqueViolation, null, false)]
    public void UniqueReturnFilterMatchesOnlyKnownConstraints(
        string sqlState,
        string? constraintName,
        bool expected)
    {
        var error = PostgreSqlFailure(sqlState, constraintName);

        Assert.Equal(expected, InvokePredicate("IsUniqueReturnViolation", error));
    }

    [Fact]
    public void UniqueReturnFilterRejectsNonPostgresErrors()
    {
        Assert.False(InvokePredicate(
            "IsUniqueReturnViolation",
            new InvalidOperationException("synthetic unrelated error")));
    }

    [Theory]
    [InlineData(PostgresErrorCodes.SerializationFailure, true)]
    [InlineData(PostgresErrorCodes.DeadlockDetected, true)]
    [InlineData(PostgresErrorCodes.UniqueViolation, false)]
    public void ConcurrencyFilterMatchesOnlySerializationAndDeadlockStates(
        string sqlState,
        bool expected)
    {
        var error = PostgreSqlFailure(sqlState);

        Assert.Equal(expected, InvokePredicate("IsConcurrencyConflict", error));
    }

    [Fact]
    public void ConcurrencyFilterAlsoMatchesEntityFrameworkConcurrencyExceptions()
    {
        Assert.True(InvokePredicate(
            "IsConcurrencyConflict",
            new DbUpdateConcurrencyException("synthetic concurrency conflict")));
    }

    [Fact]
    public void ConcurrencyFilterRejectsUnrelatedExceptions()
    {
        Assert.False(InvokePredicate(
            "IsConcurrencyConflict",
            new InvalidOperationException("synthetic unrelated error")));
    }

    [Fact]
    public void PostgresLookupTraversesWrappedExceptionsAndHandlesPlainExceptions()
    {
        var postgresError = PostgreSqlFailure(PostgresErrorCodes.SerializationFailure);
        var wrapped = new DbUpdateException("synthetic database error", new InvalidOperationException("wrapper", postgresError));

        Assert.Same(postgresError, InvokePostgresLookup(wrapped));
        Assert.Null(InvokePostgresLookup(new InvalidOperationException("no postgres error")));
    }

    private static bool InvokePredicate(string methodName, Exception error)
    {
        var method = typeof(LoanReturnService).GetMethod(
            methodName,
            BindingFlags.NonPublic | BindingFlags.Static);
        Assert.NotNull(method);

        return Assert.IsType<bool>(method.Invoke(null, [error]));
    }

    private static PostgresException? InvokePostgresLookup(Exception error)
    {
        var method = typeof(LoanReturnService).GetMethod(
            "FindPostgresException",
            BindingFlags.NonPublic | BindingFlags.Static);
        Assert.NotNull(method);

        return (PostgresException?)method.Invoke(null, [error]);
    }

    private static PostgresException PostgreSqlFailure(
        string sqlState,
        string? constraintName = null) =>
        new(
            "synthetic PostgreSQL failure",
            "ERROR",
            "ERROR",
            sqlState,
            constraintName: constraintName);
}
