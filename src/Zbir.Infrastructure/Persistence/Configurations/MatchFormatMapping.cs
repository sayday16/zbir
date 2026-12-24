using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Zbir.Domain.Games;

namespace Zbir.Infrastructure.Persistence.Configurations;

internal static class MatchFormatMapping
{
    public static void HasMatchFormat<TEntity>(
        this EntityTypeBuilder<TEntity> builder,
        Expression<Func<TEntity, MatchFormat?>> property)
        where TEntity : class
    {
        builder.ComplexProperty(property).IsRequired();
        builder.ToTable(table => table.HasCheckConstraint(
            $"CK_{builder.Metadata.GetTableName()}_Format",
            $"""
            "Format_Minutes" BETWEEN 1 AND {MatchFormat.MaxMinutes}
            AND "Format_GoalLimit" BETWEEN 1 AND {MatchFormat.MaxGoalLimit}
            AND "Format_PlayersOnField" BETWEEN 1 AND {MatchFormat.MaxPlayersOnField}
            """.ReplaceLineEndings(" ")));
    }
}
