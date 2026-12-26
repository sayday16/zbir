using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Telegram.Bot.Exceptions;
using Zbir.Domain.Groups;
using Zbir.Domain.Polls;
using Zbir.Domain.Reminders;
using Zbir.Infrastructure.Monobank;
using Zbir.Infrastructure.Persistence;
using Zbir.Infrastructure.Telegram;

namespace Zbir.Worker;

public sealed class TelegramCommand(
    ZbirDbContext dbContext,
    MonobankClient monobank,
    TimeProvider timeProvider,
    BotProfile? profile = null,
    RestoredDataService? restoredData = null)
{
    private const int CodeBytes = 16;

    private const string Usage = """
        Usage:
          telegram code <groupId>
          telegram schedule <groupId> <poll day> <HH:mm> <game day> <HH:mm>
          telegram reminders <groupId> <day> <HH:mm>
          telegram reminders <groupId> off
          telegram restored
        """;

    public async Task<int> RunAsync(string[] args)
    {
        Console.OutputEncoding = Encoding.UTF8;

        try
        {
            return await ExecuteAsync(args);
        }
        catch (RequestException exception)
        {
            Console.Error.WriteLine($"Telegram is not available: {exception.Message}");
            return 1;
        }
    }

    private async Task<int> ExecuteAsync(string[] args)
    {
        switch (args)
        {
            case ["code", var id] when Guid.TryParse(id, out var groupId):
                return await IssueCodeAsync(groupId);
            case ["schedule", var id, var pollDay, var pollTime, var gameDay, var gameTime]
                when Guid.TryParse(id, out var groupId)
                    && TryParseDay(pollDay, out var parsedPollDay)
                    && TryParseTime(pollTime, out var parsedPollTime)
                    && TryParseDay(gameDay, out var parsedGameDay)
                    && TryParseTime(gameTime, out var parsedGameTime):
                return await SetScheduleAsync(
                    groupId,
                    parsedPollDay,
                    parsedPollTime,
                    parsedGameDay,
                    parsedGameTime);
            case ["reminders", var id, "off"] when Guid.TryParse(id, out var groupId):
                return await TurnRemindersOffAsync(groupId);
            case ["reminders", var id, var day, var time]
                when Guid.TryParse(id, out var groupId)
                    && TryParseDay(day, out var parsedDay)
                    && TryParseTime(time, out var parsedTime)
                    && parsedTime < ReminderSchedule.EndTime:
                return await SetRemindersAsync(groupId, parsedDay, parsedTime);
            case ["restored"]:
                return await AssumeEverythingSentAsync();
            default:
                Console.Error.WriteLine(Usage);
                return 2;
        }
    }

    private async Task<int> IssueCodeAsync(Guid groupId)
    {
        if (profile is null)
        {
            Console.Error.WriteLine("Telegram:Token is not set.");
            return 1;
        }

        if (await FindGroupAsync(groupId) is not { } group)
        {
            return 1;
        }

        var username = await profile.GetUsernameAsync(CancellationToken.None);
        var code = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(CodeBytes));
        group.IssueConnectionCode(code, timeProvider.GetUtcNow());
        await dbContext.SaveChangesAsync();
        Console.WriteLine($"Send this message to the group chat within an hour: /connect@{username} {code}");

        return 0;
    }

    private async Task<int> AssumeEverythingSentAsync()
    {
        if (restoredData is null)
        {
            Console.Error.WriteLine("Telegram:Token is not set.");
            return 1;
        }

        await restoredData.AssumeEverythingSentAsync(CancellationToken.None);
        Console.WriteLine("Unfinished messages will not be repeated.");

        return 0;
    }

    private async Task<int> SetScheduleAsync(
        Guid groupId,
        DayOfWeek pollDay,
        TimeOnly pollTime,
        DayOfWeek gameDay,
        TimeOnly gameTime)
    {
        if (await FindGroupAsync(groupId) is null)
        {
            return 1;
        }

        var schedule = await dbContext.PollSchedules.SingleOrDefaultAsync(schedule => schedule.GroupId == groupId);

        if (schedule is null)
        {
            dbContext.PollSchedules.Add(PollSchedule.Create(groupId, pollDay, pollTime, gameDay, gameTime));
        }
        else
        {
            schedule.Change(pollDay, pollTime, gameDay, gameTime);
        }

        await dbContext.SaveChangesAsync();
        Console.WriteLine("Schedule is saved.");

        return 0;
    }

    private async Task<int> SetRemindersAsync(Guid groupId, DayOfWeek day, TimeOnly time)
    {
        if (await FindGroupAsync(groupId) is null)
        {
            return 1;
        }

        await UpdatePaymentUrlAsync(groupId);
        var now = timeProvider.GetUtcNow();
        var schedule = await dbContext.ReminderSchedules
            .SingleOrDefaultAsync(schedule => schedule.GroupId == groupId);

        if (schedule is null)
        {
            dbContext.ReminderSchedules.Add(ReminderSchedule.Create(groupId, day, time, now));
        }
        else
        {
            schedule.Change(day, time, now);
        }

        await dbContext.SaveChangesAsync();
        Console.WriteLine($"Reminders are on: {day} {time:HH\\:mm}, Kyiv time.");

        return 0;
    }

    private async Task<int> TurnRemindersOffAsync(Guid groupId)
    {
        await dbContext.ReminderSchedules.Where(schedule => schedule.GroupId == groupId).ExecuteDeleteAsync();
        Console.WriteLine("Reminders are off.");

        return 0;
    }

    private async Task UpdatePaymentUrlAsync(Guid groupId)
    {
        var connection = await dbContext.JarConnections.SingleOrDefaultAsync(jar => jar.GroupId == groupId);

        if (connection is null)
        {
            return;
        }

        try
        {
            var jars = await monobank.GetJarsAsync();
            connection.SetPaymentUrl(jars.SingleOrDefault(jar => jar.Id == connection.JarId)?.PaymentUrl);
        }
        catch (MonobankException exception)
        {
            Console.Error.WriteLine(exception.Message);
        }

        Console.WriteLine(connection.PaymentUrl is null
            ? "The jar link is unknown, reminders will not contain it."
            : "Reminders will contain the jar link.");
    }

    private async Task<Group?> FindGroupAsync(Guid groupId)
    {
        var group = await dbContext.Groups.SingleOrDefaultAsync(group => group.Id == groupId);

        if (group is null)
        {
            Console.Error.WriteLine("Group is not found.");
        }

        return group;
    }

    private static bool TryParseDay(string text, out DayOfWeek day) =>
        Enum.TryParse(text, ignoreCase: true, out day) && Enum.IsDefined(day);

    private static bool TryParseTime(string text, out TimeOnly time) =>
        TimeOnly.TryParseExact(text, "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out time);
}
