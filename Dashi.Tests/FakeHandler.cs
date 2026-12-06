using System.Collections.Concurrent;
using System.Net;

namespace Dashi.Tests;

/// <summary>An HTTP handler that answers from a function, recording requests.</summary>
public sealed class FakeHandler : HttpMessageHandler {
  private Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>>
    respond_;

  public FakeHandler(Func<HttpRequestMessage, CancellationToken,
                       Task<HttpResponseMessage>>? respond = null) {
    respond_ =
      respond ?? ((_, _) => Task.FromResult(Status(HttpStatusCode.OK)));
  }

  public ConcurrentQueue<Uri> Requests { get; } = new();

  public void Respond(Func<HttpRequestMessage, CancellationToken,
                        Task<HttpResponseMessage>> respond) {
    respond_ = respond;
  }

  public void Respond(Func<Uri, HttpResponseMessage> respond) {
    respond_ = (request, _) => Task.FromResult(respond(request.RequestUri!));
  }

  public static HttpResponseMessage Status(HttpStatusCode status) {
    return new HttpResponseMessage(status) {
      Content = new StringContent("")
    };
  }

  protected override Task<HttpResponseMessage> SendAsync(
    HttpRequestMessage request,
    CancellationToken cancellation) {
    Requests.Enqueue(request.RequestUri!);
    return respond_(request, cancellation);
  }
}