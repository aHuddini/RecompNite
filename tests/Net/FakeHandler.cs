using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

namespace RecompNite.Tests.Net
{
    // answers each request from a queue; an Exception in the queue is thrown instead
    public class FakeHandler : HttpMessageHandler
    {
        private readonly Queue<object> _replies = new Queue<object>();
        public List<HttpRequestMessage> Requests { get; } = new List<HttpRequestMessage>();

        public FakeHandler Reply(HttpStatusCode code, string body = "", string etag = null, int? retryAfterSeconds = null)
        {
            var r = new HttpResponseMessage(code) { Content = new StringContent(body) };
            if (etag != null) r.Headers.ETag = new System.Net.Http.Headers.EntityTagHeaderValue(etag);
            if (retryAfterSeconds.HasValue)
                r.Headers.RetryAfter = new System.Net.Http.Headers.RetryConditionHeaderValue(TimeSpan.FromSeconds(retryAfterSeconds.Value));
            _replies.Enqueue(r);
            return this;
        }

        public FakeHandler Reply(byte[] body)
        {
            _replies.Enqueue(new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(body) });
            return this;
        }

        public FakeHandler Throw(Exception ex)
        {
            _replies.Enqueue(ex);
            return this;
        }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Requests.Add(request);
            var next = _replies.Dequeue();
            if (next is Exception ex) throw ex;
            // as the real handler does; callers read it to see where a redirect led
            var response = (HttpResponseMessage)next;
            response.RequestMessage = request;
            return Task.FromResult(response);
        }
    }
}
