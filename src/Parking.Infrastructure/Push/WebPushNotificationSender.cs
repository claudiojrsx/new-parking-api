using System.Net;
using System.Text.Json;
using Lib.Net.Http.WebPush;
using Lib.Net.Http.WebPush.Authentication;
using Microsoft.Extensions.Logging;
using Parking.Application.Interfaces;
// O nome PushSubscription existe nos dois lados (entidade da Maré e
// tipo da biblioteca); aqui dentro, o da biblioteca é o usado.
using LibraryPushSubscription = Lib.Net.Http.WebPush.PushSubscription;

namespace Parking.Infrastructure.Push;

/// <summary>
/// Remetente Web Push de verdade: Lib.Net.Http.WebPush 3.3.1
/// (MIT, mantida; criptografia aes128gcm — a que Chrome, Firefox e
/// Safari/Apple aceitam — e assinatura VAPID ES256). A biblioteca
/// clássica WebPush 1.0.13 só faz o aesgcm legado, que a Apple recusa;
/// a ClosureOSS.WebPush compatível com .NET 8 arrasta
/// Microsoft.Extensions.Logging.Abstractions 10 e IdentityModel 8,
/// que conflitam com a pilha ASP.NET Core 8/JWT atual (NU1605). A
/// Lib.Net.Http.WebPush não conflita com nada do projeto e o envio
/// fica atrás de <see cref="IPushNotificationSender"/>: trocar de
/// biblioteca depois é trocar só esta classe.
///
/// Sem chaves VAPID (<see cref="WebPushOptions.IsEnabled"/> false) é um
/// remetente desligado: IsEnabled false, PublicKey null e nenhum envio
/// tentado. Com chaves, cada envio tem timeout curto, não segue
/// redirect (endpoint é endereço dado pelo cliente; redirect para
/// dentro da rede seria SSRF) e não repete sozinho em Retry-After —
/// quem decide o destino da assinatura é o PushDeliveryService pelo
/// <see cref="PushSendOutcome"/>: 404/410 = assinatura morta (apaga),
/// qualquer outra falha = mantém e segue. Log sem endpoint completo,
/// sem chaves e sem título/corpo: só status e id da conta.
/// </summary>
public class WebPushNotificationSender : IPushNotificationSender
{
    /// <summary>Timeout de um envio: push service lento não segura a requisição.</summary>
    private static readonly TimeSpan SendTimeout = TimeSpan.FromSeconds(5);

    /// <summary>
    /// Quanto tempo o push service guarda a mensagem para aparelho
    /// desligado/sem rede: 1 dia. Aviso mais velho que isso já está na
    /// central; entregar atrasado só confunde.
    /// </summary>
    private const int TimeToLiveSeconds = 24 * 60 * 60;

    private readonly WebPushOptions _options;
    private readonly ILogger<WebPushNotificationSender> _logger;
    private readonly PushServiceClient? _client;
    private readonly VapidAuthentication? _vapid;

    /// <param name="httpClient">
    /// Transporte opcional (testes com handler stub). Em produção vem
    /// null da injeção de dependência e o remetente cria o próprio:
    /// sem redirect (endpoint é endereço dado pelo cliente; redirect
    /// para dentro da rede seria SSRF), sem proxy do ambiente (push
    /// service é endereço público direto) e com timeout de reserva.
    /// </param>
    public WebPushNotificationSender(WebPushOptions options,
        ILogger<WebPushNotificationSender> logger,
        HttpClient? httpClient = null)
    {
        _options = options;
        _logger = logger;
        if (!options.IsEnabled)
            return;

        // Singleton: um cliente só para o processo inteiro, como manda
        // o HttpClient.
        httpClient ??= new HttpClient(new HttpClientHandler
        {
            AllowAutoRedirect = false,
            UseProxy = false,
        })
        {
            Timeout = SendTimeout + TimeSpan.FromSeconds(5),
        };
        _client = new PushServiceClient(httpClient)
        {
            AutoRetryAfter = false,
            DefaultTimeToLive = TimeToLiveSeconds,
            DefaultAuthenticationScheme = VapidAuthenticationScheme.Vapid,
        };
        _vapid = new VapidAuthentication(options.PublicKey, options.PrivateKey)
        {
            Subject = options.Subject,
        };
    }

    public bool IsEnabled => _options.IsEnabled;

    public string? PublicKey => _options.IsEnabled ? _options.PublicKey : null;

    public async Task<PushSendOutcome> SendAsync(PushSubscriptionTarget target,
        PushNotificationPayload payload,
        CancellationToken cancellationToken = default)
    {
        if (!IsEnabled || _client is null || _vapid is null)
            return PushSendOutcome.Failed;

        var subscription = new LibraryPushSubscription
        {
            Endpoint = target.Endpoint,
        };
        subscription.SetKey(PushEncryptionKeyName.P256DH, target.P256dh);
        subscription.SetKey(PushEncryptionKeyName.Auth, target.Auth);
        var message = new PushMessage(JsonSerializer.Serialize(new
        {
            title = payload.Title,
            body = payload.Body,
            url = payload.Url,
            notificationId = payload.NotificationId,
            category = payload.Category,
            tag = payload.Tag,
        }))
        {
            TimeToLive = TimeToLiveSeconds,
            Urgency = PushMessageUrgency.Normal,
        };

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(
            cancellationToken);
        timeout.CancelAfter(SendTimeout);
        try
        {
            await _client.RequestPushMessageDeliveryAsync(
                subscription, message, _vapid,
                VapidAuthenticationScheme.Vapid, timeout.Token);
            return PushSendOutcome.Delivered;
        }
        catch (PushServiceClientException exception)
        {
            if (exception.StatusCode is HttpStatusCode.NotFound
                or HttpStatusCode.Gone)
            {
                _logger.LogInformation(
                    "Web Push: assinatura da conta {UserId} respondeu " +
                    "{StatusCode} (morta) e será removida.",
                    target.UserId, (int)exception.StatusCode);
                return PushSendOutcome.Gone;
            }
            _logger.LogWarning(
                "Web Push: push service respondeu {StatusCode} para a " +
                "conta {UserId}; assinatura mantida, aviso segue na central.",
                (int)exception.StatusCode, target.UserId);
            return PushSendOutcome.Failed;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // Requisição cancelada depois do commit: best-effort.
            return PushSendOutcome.Failed;
        }
        catch (Exception exception)
        {
            // Timeout, DNS, TLS, chave recusada na criptografia etc.
            // A mensagem da exceção pode conter o endpoint em alguns
            // casos de rede — loga só o tipo, nunca a mensagem inteira.
            _logger.LogWarning(
                "Web Push: falha ao enviar para a conta {UserId} " +
                "({ExceptionType}); assinatura mantida, aviso segue na central.",
                target.UserId, exception.GetType().Name);
            return PushSendOutcome.Failed;
        }
    }
}
