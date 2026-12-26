namespace Zbir.Infrastructure.Telegram;

internal enum PaymentAction
{
    ShowCard = 'o',
    Change = 'c',
    ListMembers = 'l',
    ChooseMember = 'm',
    AssignAlways = 'r',
    AssignOnce = 't',
    Ignore = 'i'
}
