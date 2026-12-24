using Zbir.Domain.Recording;

namespace Zbir.Infrastructure.Games;

public sealed record ActionResult(Guid Id, ActionOutcome Outcome, string? Reason);
