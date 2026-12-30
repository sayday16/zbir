using System.Collections.Concurrent;
using Telegram.Bot;
using Telegram.Bot.Args;
using Telegram.Bot.Exceptions;
using Telegram.Bot.Requests;
using Telegram.Bot.Requests.Abstractions;
using Telegram.Bot.Types;
using Telegram.Bot.Types.ReplyMarkups;

namespace Zbir.Infrastructure.Tests.Telegram;

internal sealed class FakeBot : ITelegramBotClient
{
    public const string Username = "zbir_test_bot";

    private readonly ConcurrentQueue<object> _requests = [];
    private readonly ConcurrentDictionary<long, string> _pollIds = [];

    public event AsyncEventHandler<ApiRequestEventArgs>? OnMakingApiRequest
    {
        add { }
        remove { }
    }

    public event AsyncEventHandler<ApiResponseEventArgs>? OnApiResponseReceived
    {
        add { }
        remove { }
    }

    public Exception? PollFailure { get; set; }

    public Exception? MessageFailure { get; set; }

    public Dictionary<long, Exception> MessageFailures { get; } = [];

    public Exception? ChatFailure { get; set; }

    public int ChatPeople { get; set; }

    public Queue<Update[]> Updates { get; } = new();

    public bool LocalBotServer => false;

    public long BotId => 1;

    public TimeSpan Timeout { get; set; }

    public IExceptionParser ExceptionsParser { get; set; } = new DefaultExceptionParser();

    public IReadOnlyList<SendMessageRequest> Messages => [.. _requests.OfType<SendMessageRequest>()];

    public IReadOnlyList<EditMessageTextRequest> Edits => [.. _requests.OfType<EditMessageTextRequest>()];

    public IReadOnlyList<string?> Answers =>
        [.. _requests.OfType<AnswerCallbackQueryRequest>().Select(answer => answer.Text)];

    public IReadOnlyList<InlineKeyboardMarkup> Keyboards =>
    [
        .. _requests
            .Select(request => request switch
            {
                SendMessageRequest message => message.ReplyMarkup as InlineKeyboardMarkup,
                EditMessageTextRequest edit => edit.ReplyMarkup,
                _ => null
            })
            .OfType<InlineKeyboardMarkup>()
    ];

    public IReadOnlyList<GetUpdatesRequest> UpdateRequests => [.. _requests.OfType<GetUpdatesRequest>()];

    public IReadOnlyList<SetWebhookRequest> Webhooks => [.. _requests.OfType<SetWebhookRequest>()];

    public string LastPollIdIn(long chatId) => _pollIds[chatId];

    public IReadOnlyList<SendPollRequest> PollsIn(long chatId) =>
        [.. _requests.OfType<SendPollRequest>().Where(poll => poll.ChatId.Identifier == chatId)];

    public IReadOnlyList<string> TextsTo(long chatId) =>
        [.. Messages.Where(message => message.ChatId?.Identifier == chatId).Select(message => message.Text)];

    public SendMessageRequest LastMessageTo(long chatId) =>
        Messages.Last(message => message.ChatId?.Identifier == chatId);

    public Task<TResponse> SendRequest<TResponse>(
        IRequest<TResponse> request,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        _requests.Enqueue(request);
        object response = request switch
        {
            GetMeRequest => new BotFullInfo { Id = BotId, IsBot = true, FirstName = "Zbir", Username = Username },
            GetUpdatesRequest => Updates.TryDequeue(out var updates) ? updates : [],
            SendPollRequest when PollFailure is not null => throw PollFailure,
            SendPollRequest poll => new Message { Poll = new Poll { Id = CreatePollId(poll) } },
            SendMessageRequest when MessageFailure is not null => throw MessageFailure,
            SendMessageRequest message when FindFailure(message) is { } failure => throw failure,
            SendMessageRequest or EditMessageTextRequest => new Message(),
            AnswerCallbackQueryRequest or SetMyCommandsRequest or SetChatMenuButtonRequest => true,
            SetWebhookRequest or DeleteWebhookRequest => true,
            GetChatMemberCountRequest when ChatFailure is not null => throw ChatFailure,
            GetChatMemberCountRequest => ChatPeople,
            _ => throw new NotSupportedException(request.GetType().Name)
        };

        return Task.FromResult((TResponse)response);
    }

    private Exception? FindFailure(SendMessageRequest message) =>
        MessageFailures.GetValueOrDefault(message.ChatId?.Identifier ?? 0);

    private string CreatePollId(SendPollRequest poll) =>
        _pollIds[poll.ChatId.Identifier!.Value] = $"poll-{Guid.NewGuid()}";

    public Task<bool> TestApi(CancellationToken cancellationToken = default) => Task.FromResult(true);

    public Task DownloadFile(string filePath, Stream destination, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public Task DownloadFile(TGFile file, Stream destination, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();
}
