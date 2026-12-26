using System.Text;
using Microsoft.EntityFrameworkCore;
using Telegram.Bot.Types.ReplyMarkups;
using Zbir.Domain.Groups;
using Zbir.Domain.Payments;

namespace Zbir.Infrastructure.Tests.Telegram;

public sealed class PaymentReviewServiceTests(PostgresFixture postgres)
    : IClassFixture<PostgresFixture>, IAsyncLifetime
{
    private const string Nickname = "Від: 🦊";
    private const string Always = "Запам'ятати";
    private const string Once = "Лише цей раз";
    private const string Another = "Інший учасник";
    private const string Ignore = "Не за футзал";
    private const string Change = "Змінити";

    private static readonly DateTimeOffset CountsFrom = TelegramScenario.Kyiv("2026-01-10T00:00");
    private static readonly DateTimeOffset PaidAt = TelegramScenario.Kyiv("2026-01-18T14:30");

    private readonly TelegramScenario _scenario = new(postgres);
    private Member _andrii = null!;
    private Member _bohdan = null!;

    [Fact]
    public async Task Import_UnclearPayment_SendsOneCardToOrganizer()
    {
        await StartAsync();
        _scenario.Statement.Add("Від: Андрій Інший", occurredAt: PaidAt, comment: "за гру");

        await _scenario.ImportPaymentsAsync();
        await _scenario.ImportPaymentsAsync();

        Assert.Equal(
            "«Thursday Futsal»: платіж 20 грн, 18.01.2026 о 14:30\n"
            + "Підпис: Від: Андрій Інший\nКоментар: за гру\n\nЗа кого ця оплата?",
            Assert.Single(Cards));
        Assert.Equal(["Андрій Тестовий", Another, Ignore], LastButtons.Select(button => button.Text));
    }

    [Fact]
    public async Task Import_KnownPayer_SendsNoCard()
    {
        await StartAsync();
        _scenario.Statement.Add("Від: Андрій Тестовий", occurredAt: PaidAt);

        await _scenario.ImportPaymentsAsync();

        Assert.Empty(Cards);
        Assert.Equal(2000, await GetBalanceAsync(_andrii));
    }

    [Fact]
    public async Task Choose_Remembered_CreditsAndRecognizesNextPayment()
    {
        await StartWithPaymentAsync();

        await ChooseAsync("Андрій Тестовий", Always);
        Assert.EndsWith(
            "Зараховано: Андрій Тестовий, 20 грн.\nПідпис запам'ятовано.",
            _scenario.Bot.Edits[^1].Text);
        await ImportAsync();

        Assert.Equal(4000, await GetBalanceAsync(_andrii));
        Assert.Single(Cards);
    }

    [Fact]
    public async Task Choose_OnlyOnce_AsksAboutNextPayment()
    {
        await StartWithPaymentAsync();

        await ChooseAsync("Андрій Тестовий", Once);
        await ImportAsync();

        Assert.Equal(2000, await GetBalanceAsync(_andrii));
        Assert.Equal(2, Cards.Count);
    }

    [Fact]
    public async Task Choose_NotConfirmedYet_CreditsNothing()
    {
        await StartWithPaymentAsync();

        await PressAsync(Another);
        await PressAsync("Андрій Тестовий");
        await PressAsync("Назад");

        Assert.Equal(0, await CountEntriesAsync());
        Assert.EndsWith("За кого ця оплата?", _scenario.Bot.Edits[^1].Text);
    }

    [Fact]
    public async Task Choose_NoSignature_CreditsWithoutQuestion()
    {
        await StartAsync();
        await ImportAsync(description: null);

        await PressAsync(Another);
        await PressAsync("Андрій Тестовий");

        Assert.Equal(2000, await GetBalanceAsync(_andrii));
    }

    [Fact]
    public async Task Press_SameButtonAgain_CreditsOnce()
    {
        await StartWithPaymentAsync();
        await ChooseAsync("Андрій Тестовий", Always);

        await PressAsync(Always);

        Assert.Equal("Цей платіж уже розібрано.", _scenario.Bot.Answers[^1]);
        Assert.Equal(1, await CountEntriesAsync());
        Assert.Equal(2000, await GetBalanceAsync(_andrii));
    }

    [Fact]
    public async Task Press_ConcurrentDifferentDecisions_ApplyOnlyOne()
    {
        await StartWithPaymentAsync();
        await PressAsync(Another);
        var bohdan = _scenario.FindButton("Богдан Вигаданий");
        await PressAsync("Андрій Тестовий");
        InlineKeyboardButton[] buttons = [_scenario.FindButton(Once), _scenario.FindButton(Always)];
        await PressAsync(bohdan);
        buttons = [.. buttons, _scenario.FindButton(Once), _scenario.FindButton(Always), _scenario.FindButton(Ignore)];

        await Task.WhenAll(buttons.Select(PressAsync));

        Assert.InRange(await CountEntriesAsync(), 0, 1);
        Assert.Equal(1, _scenario.Bot.Answers.Count(answer => answer is "Зараховано" or "Не зараховано"));
    }

    [Theory]
    [InlineData(Once)]
    [InlineData(Ignore)]
    public async Task Press_OldCopyOfCard_DoesNotMovePayment(string oldDecision)
    {
        await StartWithPaymentAsync();
        await PressAsync(Another);
        await PressAsync("Богдан Вигаданий");
        var oldButton = _scenario.FindButton(oldDecision);
        await _scenario.WriteAsync(_scenario.OrganizerId, "/payments");
        await ChooseAsync("Андрій Тестовий", Once);

        await PressAsync(oldButton);

        Assert.Equal(2000, await GetBalanceAsync(_andrii));
        Assert.Equal(0, await GetBalanceAsync(_bohdan));
        Assert.Contains("Зараховано: Андрій Тестовий", _scenario.Bot.Edits[^1].Text);
    }

    [Fact]
    public async Task Press_CreditedByImportMeanwhile_ChangesNothing()
    {
        await StartAsync();
        await ImportAsync("Від: Василь Новий");
        await PressAsync(Another);
        await PressAsync("Андрій Тестовий");
        var newcomer = await AddMemberAsync("Василь Новий");
        await _scenario.ImportPaymentsAsync();

        await PressAsync(Once);

        Assert.Equal(2000, await GetBalanceAsync(newcomer));
        Assert.Equal(0, await GetBalanceAsync(_andrii));
    }

    [Fact]
    public async Task Press_NotOrganizer_ChangesNothingAndShowsNothing()
    {
        await StartWithPaymentAsync();
        var strangers = new[] { _andrii.TelegramUserId!.Value, TelegramScenario.NewTelegramId() };
        await using var otherGroup = new TelegramScenario(postgres);
        await otherGroup.ConnectAsync();
        await PressAsync(Another);
        await PressAsync("Андрій Тестовий");
        InlineKeyboardButton[] buttons =
        [
            .. new[] { Another, "Андрій Тестовий", Always, Once, Ignore, "Назад" }.Select(_scenario.FindButton)
        ];
        var editCount = _scenario.Bot.Edits.Count;

        foreach (var userId in strangers.Append(otherGroup.OrganizerId))
        {
            foreach (var button in buttons)
            {
                await _scenario.PressAsync(userId, button);
                Assert.Equal("Відповідає лише організатор.", _scenario.Bot.Answers[^1]);
            }
        }

        Assert.Equal(editCount, _scenario.Bot.Edits.Count);
        Assert.Equal(BankTransactionStatus.Pending, await LoadStatusAsync());
    }

    [Fact]
    public async Task Press_NotOrganizerOnChange_ChangesNothing()
    {
        await StartWithPaymentAsync();
        await PressAsync(Ignore);
        var editCount = _scenario.Bot.Edits.Count;

        await _scenario.PressAsync(_andrii.TelegramUserId!.Value, Change);

        Assert.Equal(editCount, _scenario.Bot.Edits.Count);
    }

    [Fact]
    public async Task Change_WrongMember_MovesPaymentWithReversalAndForgetsSignature()
    {
        await StartWithPaymentAsync();
        await ChooseAsync("Андрій Тестовий", Always);

        await PressAsync(Change);
        await ChooseAsync("Богдан Вигаданий", Once);
        await PressAsync(Once);

        Assert.Equal(0, await GetBalanceAsync(_andrii));
        Assert.Equal(2000, await GetBalanceAsync(_bohdan));
        Assert.Equal(3, await CountEntriesAsync());
        Assert.False(await _scenario.QueryAsync(
            dbContext => dbContext.PayerAliases.AnyAsync(alias => alias.GroupId == _scenario.Group.Id)));
    }

    [Fact]
    public async Task Change_CreditedToIgnoredAndBack_KeepsCorrectBalance()
    {
        await StartWithPaymentAsync();
        await ChooseAsync("Андрій Тестовий", Once);

        await PressAsync(Change);
        await PressAsync(Ignore);
        Assert.Equal(0, await GetBalanceAsync(_andrii));
        Assert.EndsWith("нікому не зараховано.", _scenario.Bot.Edits[^1].Text);
        await PressAsync(Change);
        await ChooseAsync("Андрій Тестовий", Once);

        Assert.Equal(2000, await GetBalanceAsync(_andrii));
        Assert.Equal(3, await CountEntriesAsync());
    }

    [Fact]
    public async Task Ignore_Payment_LeavesQueueWithoutCredit()
    {
        await StartWithPaymentAsync();

        await PressAsync(Ignore);
        await PressAsync(Ignore);

        Assert.Equal(BankTransactionStatus.Ignored, await LoadStatusAsync());
        Assert.Equal(0, await CountEntriesAsync());
    }

    [Fact]
    public async Task Payments_Organizer_SeesFirstTenAndCount()
    {
        await StartAsync();

        for (var number = 0; number < 11; number++)
        {
            _scenario.Statement.Add(Nickname, occurredAt: PaidAt);
        }

        await _scenario.ImportPaymentsAsync();
        await _scenario.WriteAsync(_scenario.OrganizerId, "/payments");

        Assert.Equal(21, Cards.Count);
        Assert.StartsWith("Ще платежів: 1.", _scenario.Bot.LastMessageTo(_scenario.OrganizerId).Text);
    }

    [Fact]
    public async Task Payments_NothingWaiting_SaysSo()
    {
        await StartAsync();

        await _scenario.WriteAsync(_scenario.OrganizerId, "/payments");

        Assert.Equal("Нерозібраних платежів немає.", _scenario.Bot.LastMessageTo(_scenario.OrganizerId).Text);
    }

    [Fact]
    public async Task Payments_NotOrganizer_SeesNoPayments()
    {
        await StartWithPaymentAsync();
        var playerId = _andrii.TelegramUserId!.Value;

        await _scenario.WriteAsync(playerId, "/payments");

        Assert.Equal("Ця команда лише для організатора.", Assert.Single(_scenario.Bot.TextsTo(playerId)));
    }

    [Theory]
    [InlineData("pay:")]
    [InlineData("pay:x:1-0:AAAAAAAAAAAAAAAAAAAAAA:")]
    [InlineData("pay:i:1-0:AAAAAAAAAAAAAAAAAAAAAA:")]
    [InlineData("pay:i:1-0:!!!!!!!!!!!!!!!!!!!!!!:")]
    public async Task Press_UnknownData_IsAnswered(string data)
    {
        await StartAsync();

        await PressAsync(InlineKeyboardButton.WithCallbackData("Test", data));

        Assert.Equal("Ця кнопка вже не діє.", _scenario.Bot.Answers[^1]);
    }

    [Fact]
    public async Task Press_MemberOfAnotherGroup_IsRejected()
    {
        await StartWithPaymentAsync();
        await using var otherGroup = new TelegramScenario(postgres);
        await otherGroup.ConnectAsync();
        var stranger = Member.Create(otherGroup.Group.Id, "Чужий Гравець", CountsFrom);
        await otherGroup.SaveAsync(stranger);
        await PressAsync(Another);
        await PressAsync("Андрій Тестовий");
        var data = _scenario.FindButton(Once).CallbackData!;
        var strangerData = data[..(data.LastIndexOf(':') + 1)]
            + System.Buffers.Text.Base64Url.EncodeToString(stranger.Id.ToByteArray());

        await PressAsync(InlineKeyboardButton.WithCallbackData("Test", strangerData));

        Assert.Equal("Цього учасника немає в групі.", _scenario.Bot.Answers[^1]);
        Assert.Equal(0, await CountEntriesAsync());
    }

    [Fact]
    public async Task Buttons_AllCards_FitTelegramLimit()
    {
        await StartWithPaymentAsync();
        await ChooseAsync("Андрій Тестовий", Always);
        await PressAsync(Change);

        Assert.All(
            _scenario.Bot.Keyboards
                .SelectMany(keyboard => keyboard.InlineKeyboard)
                .SelectMany(row => row)
                .Where(button => button.CallbackData is not null),
            button => Assert.InRange(Encoding.UTF8.GetByteCount(button.CallbackData!), 1, 64));
    }

    public Task InitializeAsync() => Task.CompletedTask;

    public Task DisposeAsync() => _scenario.DisposeAsync().AsTask();

    private IReadOnlyList<string> Cards =>
        [.. _scenario.Bot.TextsTo(_scenario.OrganizerId).Where(text => text.Contains("За кого ця оплата?"))];

    private IEnumerable<InlineKeyboardButton> LastButtons =>
        _scenario.Bot.Keyboards[^1].InlineKeyboard.Select(row => Assert.Single(row));

    private async Task StartAsync()
    {
        await _scenario.ConnectAsync();
        var owner = await AddMemberAsync("Власник Банки");
        _andrii = await AddMemberAsync("Андрій Тестовий");
        _bohdan = await AddMemberAsync("Богдан Вигаданий");
        await _scenario.SaveAsync(JarConnection.Create($"test-jar-{Guid.NewGuid()}", owner, CountsFrom));
    }

    private async Task StartWithPaymentAsync()
    {
        await StartAsync();
        await ImportAsync();
    }

    private async Task<Member> AddMemberAsync(string name)
    {
        var member = Member.Create(_scenario.Group.Id, name, CountsFrom);
        member.LinkTelegram(TelegramScenario.NewTelegramId());
        await _scenario.SaveAsync(member);

        return member;
    }

    private Task ImportAsync(string? description = Nickname)
    {
        _scenario.Statement.Add(description, occurredAt: PaidAt);

        return _scenario.ImportPaymentsAsync();
    }

    private async Task ChooseAsync(string name, string decision)
    {
        await PressAsync(Another);
        await PressAsync(name);
        await PressAsync(decision);
    }

    private Task PressAsync(string buttonText) => _scenario.PressAsync(_scenario.OrganizerId, buttonText);

    private Task PressAsync(InlineKeyboardButton button) => _scenario.PressAsync(_scenario.OrganizerId, button);

    private Task<long> GetBalanceAsync(Member member) => _scenario.QueryAsync(
        dbContext => dbContext.LedgerEntries
            .Where(entry => entry.MemberId == member.Id)
            .SumAsync(entry => entry.AmountKopecks));

    private Task<int> CountEntriesAsync() => _scenario.QueryAsync(
        dbContext => dbContext.LedgerEntries.CountAsync(entry => entry.GroupId == _scenario.Group.Id));

    private Task<BankTransactionStatus> LoadStatusAsync() => _scenario.QueryAsync(
        dbContext => dbContext.BankTransactions
            .Where(transaction => transaction.GroupId == _scenario.Group.Id)
            .Select(transaction => transaction.Status)
            .SingleAsync());
}
