using Anthropic;
using Anthropic.Exceptions;
using Anthropic.Models.Messages;

namespace Pobratym;

/// <summary>Asks Claude through Anthropic's SDK. Use <see cref="AiClient"/>, which picks the right service.</summary>
internal static class ClaudeApi
{
    // Includes the model's own reasoning, so it is well above the length of a reply
    private const int MaxTokens = 4096;

    public static async Task<string> AskAsync(ModConfig config, string system, IEnumerable<ChatTurn> turns, bool json)
    {
        // Claude wants the user first, but an NPC may be the one who starts talking
        var messages = turns.ToList();
        if (messages.FirstOrDefault()?.Role == "assistant")
        {
            messages.Insert(0, new ChatTurn("user", "(ti avvicini)"));
        }

        var parameters = new MessageCreateParams
        {
            Model = config.Model,
            MaxTokens = MaxTokens,
            System = json ? system + "\n\nRispondi soltanto con un oggetto JSON valido, senza altro testo." : system,
            Messages =
            [
                .. messages.Select(turn =>
                    turn.Role == "assistant"
                        ? (MessageParam)new AssistantMessageParam { Content = turn.Content }
                        : new UserMessageParam { Content = turn.Content }
                ),
            ],
            // A chat line needs a quick answer more than a deep one
            OutputConfig = new OutputConfig { Effort = Effort.Low },
        };

        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(Math.Clamp(config.TimeoutSeconds, 5, 600)));
        try
        {
            using var client = new AnthropicClient { ApiKey = config.ApiKey, BaseUrl = config.Url.Trim() };
            var response = await client.Messages.Create(parameters, timeout.Token);
            if (response.StopReason == "refusal")
            {
                throw new AiException("Claude non ha voluto rispondere a questo messaggio.");
            }

            return string.Concat(response.Content.Select(block => block.Value).OfType<TextBlock>().Select(block => block.Text));
        }
        catch (OperationCanceledException e)
        {
            throw new AiException($"Claude non ha risposto entro {config.TimeoutSeconds} secondi.", e);
        }
        catch (AnthropicUnauthorizedException e)
        {
            throw new AiException("Claude ha rifiutato la chiave API. Controllala nel pannello di Pobratym.", e);
        }
        catch (AnthropicNotFoundException e)
        {
            throw new AiException($"Claude non conosce il modello {config.Model}.", e);
        }
        catch (AnthropicRateLimitException e)
        {
            throw new AiException("Claude ha raggiunto il limite di richieste. Riprova tra poco.", e);
        }
        catch (AnthropicServiceException e)
        {
            throw new AiException($"Claude ha risposto con un errore: {e.Message}", e);
        }
        catch (AnthropicIOException e)
        {
            throw new AiException("Non riesco a contattare Claude. Controlla la connessione.", e);
        }
    }
}
