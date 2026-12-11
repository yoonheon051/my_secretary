// 인터넷 요청 공통 도구 + OAuth 로그인 때 브라우저가 돌아오는 이 PC 안의 작은 웹 서버
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Web;

namespace MySecretary
{
    public class HttpError : Exception
    {
        public readonly int Code;
        public readonly string Body;
        public readonly HttpResponseMessage Resp;

        public HttpError(int code, string body, HttpResponseMessage resp) : base($"HTTP {code}")
        {
            Code = code;
            Body = body;
            Resp = resp;
        }
    }

    public static class Http
    {
        public static readonly HttpClient Client = new() { Timeout = TimeSpan.FromSeconds(20) };

        static Http()
        {
            Client.DefaultRequestHeaders.UserAgent.ParseAdd("Namolppaemi");
        }

        /// 요청을 보내고 본문을 글로 받음. 2xx 가 아니면 HttpError
        public static string Send(HttpRequestMessage req)
        {
            using var resp = Client.Send(req);
            string body = resp.Content.ReadAsStringAsync().GetAwaiter().GetResult();
            if (!resp.IsSuccessStatusCode)
                throw new HttpError((int)resp.StatusCode, body, resp);
            return body;
        }

        public static string Get(string url) => Send(new HttpRequestMessage(HttpMethod.Get, url));

        public static string Form(IDictionary<string, string> data)
            => string.Join("&", data.Select(kv => Uri.EscapeDataString(kv.Key) + "=" + Uri.EscapeDataString(kv.Value ?? "")));

        public static string Query(IDictionary<string, string> data) => Form(data);

        public static Dictionary<string, string> ParseQuery(string query)
        {
            var d = new Dictionary<string, string>();
            var q = HttpUtility.ParseQueryString(query ?? "");
            foreach (string k in q.AllKeys)
                if (k != null) d[k] = q[k];
            return d;
        }
    }

    /// OAuth 허용 뒤 브라우저가 돌아오는 주소(127.0.0.1 / localhost)를 잠깐 열어 두고, 돌아온 쿼리를 받음.
    /// (HttpListener 는 관리자 권한이 필요할 수 있어서 소켓으로 직접 받음)
    public class LoopbackServer : IDisposable
    {
        readonly List<TcpListener> listeners = new();
        public int Port { get; private set; }

        public LoopbackServer(int port, bool ipv6Too)
        {
            var v4 = new TcpListener(IPAddress.Loopback, port);
            v4.Start();
            listeners.Add(v4);
            Port = ((IPEndPoint)v4.LocalEndpoint).Port;
            if (ipv6Too)
            {
                try
                {
                    var v6 = new TcpListener(IPAddress.IPv6Loopback, Port);
                    v6.Start();
                    listeners.Add(v6);
                }
                catch (Exception) { }
            }
        }

        /// path 로 들어온 요청의 쿼리를 받음. page(ok) 는 브라우저에 보여 줄 글. 시간 안에 안 오면 null
        public Dictionary<string, string> Wait(string path, double timeoutSec, Func<Dictionary<string, string>, string> page)
        {
            var end = DateTime.UtcNow.AddSeconds(timeoutSec);
            while (DateTime.UtcNow < end)
            {
                foreach (var l in listeners)
                {
                    if (!l.Pending()) continue;
                    using var client = l.AcceptTcpClient();
                    client.ReceiveTimeout = 5000;
                    var stream = client.GetStream();
                    var buf = new byte[8192];
                    int n = 0;
                    try
                    {
                        while (n < buf.Length)
                        {
                            int r = stream.Read(buf, n, buf.Length - n);
                            if (r <= 0) break;
                            n += r;
                            if (Encoding.ASCII.GetString(buf, 0, n).Contains("\r\n\r\n")) break;
                        }
                    }
                    catch (Exception) { }
                    string head = Encoding.ASCII.GetString(buf, 0, n);
                    string first = head.Split("\r\n")[0];
                    var parts = first.Split(' ');
                    string target = parts.Length > 1 ? parts[1] : "/";
                    string p = target.Split('?')[0];
                    string q = target.Contains('?') ? target.Substring(target.IndexOf('?') + 1) : "";
                    if (path != null && p != path)
                    {
                        Write(stream, "404 Not Found", "");
                        continue;
                    }
                    var got = Http.ParseQuery(q);
                    if (!got.ContainsKey("code") && !got.ContainsKey("error"))
                    {
                        Write(stream, "404 Not Found", "");  // 파비콘 등 (OAuth 결과인 code·error 가 올 때까지 계속 기다림)
                        continue;
                    }
                    string msg = page(got);
                    Write(stream, "200 OK", $"<html><meta charset='utf-8'><body style='font-family:sans-serif;padding:40px'>{msg}</body></html>");
                    return got;
                }
                Thread.Sleep(200);
            }
            return null;
        }

        static void Write(NetworkStream s, string status, string html)
        {
            try
            {
                var body = Encoding.UTF8.GetBytes(html);
                var head = Encoding.ASCII.GetBytes($"HTTP/1.1 {status}\r\nContent-Type: text/html; charset=utf-8\r\nContent-Length: {body.Length}\r\nConnection: close\r\n\r\n");
                s.Write(head);
                s.Write(body);
            }
            catch (Exception) { }
        }

        public void Dispose()
        {
            foreach (var l in listeners)
            {
                try { l.Stop(); } catch (Exception) { }
            }
        }
    }
}
