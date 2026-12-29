using System.Collections.Concurrent;
using SPTarkov.Common.Models.Logging;
using SPTarkov.Server.Core.Helpers.Dialogue;
using SPTarkov.Server.Core.Helpers.Profile;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Eft.Dialog;
using SPTarkov.Server.Core.Models.Eft.Profile;
using SPTarkov.Server.Core.Models.Enums;
using SPTarkov.Server.Core.Services.Commerce;

namespace Pobratym;

/// <summary>A trader that the player finds among the chat contacts and that answers through an AI.</summary>
public sealed class TraderChatBot(
    Persona persona,
    ConfigStore configStore,
    AiClient ai,
    PromptBuilder prompts,
    DialogueHelper dialogues,
    MailSendService mail,
    ISptLogger<TraderChatBot> logger
) : IDialogueChatBot
{
    // One conversation answers one message at a time, so that replies keep the order of the questions
    private static readonly ConcurrentDictionary<string, SemaphoreSlim> Turns = new();

    public UserDialogInfo GetChatBot() =>
        new()
        {
            Id = persona.ContactId,
            Aid = persona.Aid,
            Info = new UserDialogDetails
            {
                Nickname = persona.Name,
                Side = "Usec",
                Level = 1,
                MemberCategory = MemberCategory.Trader,
                SelectedMemberCategory = MemberCategory.Trader,
            },
        };

    public ValueTask<string> HandleMessage(MongoId sessionId, SendMessageRequest request)
    {
        // The game waits for this call, so the AI answers in the background and the reply arrives as a new message
        _ = Task.Run(() => ReplyAsync(sessionId));
        return ValueTask.FromResult(request.DialogId);
    }

    private async Task ReplyAsync(MongoId sessionId)
    {
        var turn = Turns.GetOrAdd($"{sessionId}:{persona.ContactId}", _ => new SemaphoreSlim(1, 1));
        await turn.WaitAsync();
        try
        {
            var config = configStore.Current;
            var history = ReadHistory(sessionId, config.HistoryMessages);
            if (history.Count == 0 || history[^1].Role != "user")
            {
                return; // The previous reply already covered this message
            }

            var reply = await ai.AskAsync(config, prompts.Build(persona, sessionId, config.PlayerLanguage), history);
            mail.SendUserMessageToPlayer(sessionId, GetChatBot(), reply);
        }
        catch (AiException e)
        {
            logger.Warning($"[Pobratym] {persona.Name}: {e.Message} {e.InnerException?.Message}");
            mail.SendUserMessageToPlayer(sessionId, GetChatBot(), ErrorPrefix + e.Message);
        }
        catch (Exception e)
        {
            logger.Error($"[Pobratym] {persona.Name} non è riuscito a rispondere: {e}");
        }
        finally
        {
            turn.Release();
        }
    }

    private const string ErrorPrefix = "[Pobratym] ";

    /// <summary>The conversation lives in the player's profile, so the trader remembers it after a restart.</summary>
    private List<ChatTurn> ReadHistory(MongoId sessionId, int limit)
    {
        if (!dialogues.GetDialogsForProfile(sessionId).TryGetValue(persona.ContactId, out var dialogue))
        {
            return [];
        }

        var turns = new List<ChatTurn>();
        foreach (var message in (dialogue.Messages ?? []).ToArray())
        {
            if (string.IsNullOrWhiteSpace(message.Text) || message.Text.StartsWith(ErrorPrefix))
            {
                continue;
            }

            var role = message.UserId == persona.ContactId ? "assistant" : "user";
            if (turns.Count > 0 && turns[^1].Role == role)
            {
                // Some services reject two messages in a row from the same side
                turns[^1] = turns[^1] with { Content = turns[^1].Content + "\n" + message.Text };
            }
            else
            {
                turns.Add(new ChatTurn(role, message.Text));
            }
        }

        var recent = turns.TakeLast(Math.Max(limit, 1)).ToList();
        if (recent.Count > 1 && recent[0].Role == "assistant")
        {
            recent.RemoveAt(0);
        }

        return recent;
    }
}
