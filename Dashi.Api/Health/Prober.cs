using System.Net.Sockets;
using System.Security.Authentication;
using System.Text.Json.Serialization;
using Polly;
using Polly.Timeout;

namespace Dashi.Api.Health;

[JsonConverter(typeof(JsonStringEnumConverter<HealthState>))]
public enum HealthState {
  [JsonStringEnumMemberName("unknown")]
  UNKNOWN,

  [JsonStringEnumMemberName("up")]
  UP,

  [JsonStringEnumMemberName("down")]
  DOWN
}

public enum TargetKind {
  /// <summary>A service's health URL: up only for a 2xx answer.</summary>
  SERVICE,

  /// <summary>A link with <c>health</c>: up for any answer below 500.</summary>
  LINK,

  /// <summary>
  ///   A spoofed domain: up for any HTTP answer at all (a registry's 401
  ///   included), because the question is only whether DNS and TLS lead to
  ///   an internal service.
  /// </summary>
  DOMAIN
}

/// <summary>Something to check.</summary>
public sealed record ProbeTarget(TargetKind Kind, string Id, Uri Url) {
  public string Key => $"{Kind}:{Id}";
}

/// <summary>The outcome of one check.</summary>
public sealed record ProbeResult(
  HealthState State,
  double LatencyMs,
  string? Error,
  int? StatusCode
);

/// <summary>Performs one check: a GET that only waits for the response headers.</summary>
public static class Prober {
  public static ResiliencePipeline CreateTimeout(TimeSpan timeout) {
    // A timeout and nothing else: a failed check is simply retried in the
    // next round.
    return new ResiliencePipelineBuilder().AddTimeout(timeout).Build();
  }

  public static async Task<ProbeResult> ProbeAsync(HttpClient client,
                                                   ProbeTarget target,
                                                   ResiliencePipeline timeout,
                                                   TimeProvider time,
                                                   CancellationToken
                                                     cancellation) {
    long start = time.GetTimestamp();
    try {
      using HttpResponseMessage response = await timeout.ExecuteAsync(
                                             async token => {
                                               using HttpRequestMessage
                                                 request = new(
                                                   HttpMethod.Get,
                                                   target.Url
                                                 );
                                               // A fresh connection every time, so DNS and TLS are really
                                               // checked again.
                                               request.Headers.ConnectionClose =
                                                 true;
                                               return await client.SendAsync(
                                                 request,
                                                 HttpCompletionOption
                                                   .ResponseHeadersRead,
                                                 token
                                               );
                                             },
                                             cancellation
                                           );
      double latency = time.GetElapsedTime(start).TotalMilliseconds;
      int status = (int)response.StatusCode;
      bool up = target.Kind switch {
        TargetKind.SERVICE => status is >= 200 and < 300,
        TargetKind.LINK => status < 500,
        _ => true
      };
      return new ProbeResult(
        up ? HealthState.UP : HealthState.DOWN,
        latency,
        up ? null : $"HTTP {status} {response.ReasonPhrase}".TrimEnd(),
        status
      );
    } catch (TimeoutRejectedException e) {
      return Down(
        time,
        start,
        $"timeout: no answer within {e.Timeout.TotalSeconds:0.#} s"
      );
    } catch (HttpRequestException e) {
      return Down(time, start, Describe(e, target.Url));
    } catch (OperationCanceledException) when (!cancellation
                                                 .IsCancellationRequested) {
      return Down(time, start, "timeout");
    }
  }

  /// <summary>Turns a failed request into a short, specific reason.</summary>
  public static string Describe(HttpRequestException e, Uri url) {
    string detail = Innermost(e);
    return e.HttpRequestError switch {
      HttpRequestError.NameResolutionError =>
        $"DNS: {url.Host} does not resolve ({detail})",
      HttpRequestError.SecureConnectionError =>
        $"TLS: {detail}",
      HttpRequestError.ConnectionError =>
        $"connection failed: {detail}",
      HttpRequestError.ProxyTunnelError => $"proxy: {detail}",
      _ when e.InnerException is AuthenticationException =>
        $"TLS: {detail}",
      _ when e.InnerException is SocketException =>
        $"connection failed: {detail}",
      _ => detail
    };
  }

  private static string Innermost(Exception e) {
    Exception inner = e;
    while (inner.InnerException != null) {
      inner = inner.InnerException;
    }

    string message = inner.Message.TrimEnd('.');
    return message.Length > 300 ? $"{message[..297]}..." : message;
  }

  private static ProbeResult Down(TimeProvider time, long start, string error) {
    return new ProbeResult(
      HealthState.DOWN,
      time.GetElapsedTime(start).TotalMilliseconds,
      error,
      null
    );
  }
}