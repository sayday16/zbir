using Zbir.Domain.Groups;
using Zbir.Domain.Payments;

namespace Zbir.Domain.Tests.Payments;

public class PayerMatcherTests
{
    private static readonly DateTimeOffset CreatedAt = new(2026, 1, 15, 18, 0, 0, TimeSpan.Zero);
    private static readonly Guid GroupId = Guid.NewGuid();

    private readonly Member _andrii = CreateMember("Андрій Тестовий");
    private readonly Member _bohdan = CreateMember("Богдан Вигаданий");

    [Theory]
    [InlineData("Від: Андрій Тестовий")]
    [InlineData("Від: Тестовий Андрій")]
    [InlineData("Від: Andrii Testovyi")]
    [InlineData("Від: Testovyi Andrii")]
    [InlineData("Від: TESTOVYI ANDRIY")]
    [InlineData("  від:   андрій   тестовий ")]
    public void Match_FullNameInAnyForm_ReturnsMember(string description)
    {
        Assert.Equal(_andrii.Id, Match(description).MemberId);
    }

    [Theory]
    [InlineData("Юлія Згурська", "Zghurska Yuliia")]
    [InlineData("Євген Дем'янчук", "Demianchuk Yevhen")]
    [InlineData("Сергій Щербак", "Serhii Shcherbak")]
    [InlineData("Христина Їжак", "Yizhak Khrystyna")]
    [InlineData("Ольга Нечуй-Левицька", "Nechui-Levytska Olha")]
    [InlineData("Oleksii Vyhadanyi", "Вигаданий Олексій")]
    public void Match_OfficialTransliteration_ReturnsMember(string displayName, string payerName)
    {
        var member = CreateMember(displayName);

        Assert.Equal(member.Id, Match($"Від: {payerName}", [member, _bohdan]).MemberId);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("Від: ")]
    [InlineData("Від: 🦊")]
    [InlineData("Від: Лис")]
    [InlineData("Від: Андрій")]
    [InlineData("Від: Андрій Т.")]
    [InlineData("Від: Андрій Тестовий 🦊")]
    [InlineData("Від: Андрій Інший")]
    [InlineData("Від: Андрій Тестовий Богданович")]
    [InlineData("З Білої картки")]
    public void Match_NotFullName_GoesToOrganizer(string? description)
    {
        Assert.Null(Match(description).MemberId);
    }

    [Fact]
    public void Match_TwoNamesakes_GoesToOrganizerEvenAfterConfirmation()
    {
        var namesake = CreateMember("Тестовий Андрій");
        var alias = CreateAlias(_andrii, "Від: Андрій Тестовий");

        var match = Match("Від: Андрій Тестовий", [_andrii, namesake], [alias]);

        Assert.Null(match.MemberId);
        Assert.Equivalent(new[] { _andrii.Id, namesake.Id }, match.SuggestedMemberIds, strict: true);
    }

    [Theory]
    [InlineData("Від: 🦊")]
    [InlineData("Від: Лис")]
    public void Match_ConfirmedNickname_ReturnsMember(string description)
    {
        Assert.Equal(_andrii.Id, Match(description, aliases: [CreateAlias(_andrii, description)]).MemberId);
    }

    [Fact]
    public void Match_SignatureConfirmedForTwoMembers_GoesToOrganizer()
    {
        const string description = "Від: 🦊";

        var match = Match(description, aliases: [CreateAlias(_andrii, description), CreateAlias(_bohdan, description)]);

        Assert.Null(match.MemberId);
    }

    [Fact]
    public void Match_AliasContradictsFullName_GoesToOrganizer()
    {
        const string description = "Від: Андрій Тестовий";

        Assert.Null(Match(description, aliases: [CreateAlias(_bohdan, description)]).MemberId);
    }

    [Fact]
    public void Match_ConfirmationRequired_CreditsFullNameOnlyAfterConfirmation()
    {
        const string description = "Від: Андрій Тестовий";

        var first = Match(description, creditsFullNameMatch: false);
        var next = Match(description, aliases: [CreateAlias(_andrii, description)], creditsFullNameMatch: false);

        Assert.Null(first.MemberId);
        Assert.Equal([_andrii.Id], first.SuggestedMemberIds);
        Assert.Equal(_andrii.Id, next.MemberId);
    }

    [Fact]
    public void Match_SimilarName_IsOnlySuggested()
    {
        var match = Match("Від: Андрій Інший");

        Assert.Null(match.MemberId);
        Assert.Equal([_andrii.Id], match.SuggestedMemberIds);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Match_OwnerCard_AlwaysReturnsJarOwner(bool creditsFullNameMatch)
    {
        const string description = "З Чорної картки";

        var match = Match(
            description,
            aliases: [CreateAlias(_andrii, description)],
            jarOwnerId: _bohdan.Id,
            creditsFullNameMatch: creditsFullNameMatch);

        Assert.Equal(_bohdan.Id, match.MemberId);
    }

    private static Member CreateMember(string name) => Member.Create(GroupId, name, CreatedAt);

    private static PayerAlias CreateAlias(Member member, string description) =>
        PayerAlias.Create(member, PayerSignature.Normalize(description)!, Guid.NewGuid(), CreatedAt);

    private PayerMatch Match(
        string? description,
        Member[]? members = null,
        PayerAlias[]? aliases = null,
        Guid? jarOwnerId = null,
        bool creditsFullNameMatch = true) =>
        new PayerMatcher(members ?? [_andrii, _bohdan], aliases ?? [], jarOwnerId, creditsFullNameMatch)
            .Match(PayerSignature.Normalize(description));
}
