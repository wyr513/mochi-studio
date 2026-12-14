using System;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using Microsoft.Win32;

namespace MochiDesk
{
    /// <summary>
    /// 127.0.0.1 上的极小 HTTP 服务，供网页「一键放到桌面」使用。
    /// 只用 TcpListener 手写最小 HTTP，避免 HttpListener 需要管理员 URLACL 的问题。
    /// </summary>
    public class BridgeServer
    {
        const int MAX_BODY = 8 * 1024 * 1024;
        const int PORT_FROM = 47821;
        const int PORT_TO = 47830;

        TcpListener listener;
        int port;
        PetForm form;
        volatile bool running;

        public int Port { get { return port; } }

        public bool Start(PetForm owner)
        {
            form = owner;
            for (int p = PORT_FROM; p <= PORT_TO; p++)
            {
                try
                {
                    TcpListener l = new TcpListener(IPAddress.Loopback, p);
                    l.Start();
                    listener = l;
                    port = p;
                    running = true;
                    Thread t = new Thread(AcceptLoop);
                    t.IsBackground = true;
                    t.Name = "mochi-bridge";
                    t.Start();
                    PetData.Log("bridge listening 127.0.0.1:" + p);
                    return true;
                }
                catch (SocketException)
                {
                    // 端口被占用，试下一个
                }
                catch (Exception ex)
                {
                    PetData.Log("bridge bind error: " + ex.Message);
                }
            }
            PetData.Log("bridge could not bind any port");
            return false;
        }

        public void Stop()
        {
            running = false;
            try { if (listener != null) listener.Stop(); } catch { }
        }

        void AcceptLoop()
        {
            while (running)
            {
                try
                {
                    TcpClient client = listener.AcceptTcpClient();
                    ThreadPool.QueueUserWorkItem(delegate(object state) { Handle((TcpClient)state); }, client);
                }
                catch
                {
                    if (!running) return;
                }
            }
        }

        void Handle(TcpClient client)
        {
            try
            {
                client.ReceiveTimeout = 8000;
                using (client)
                using (NetworkStream ns = client.GetStream())
                {
                    string requestLine = ReadLine(ns);
                    if (String.IsNullOrEmpty(requestLine)) return;
                    string[] parts = requestLine.Split(' ');
                    if (parts.Length < 2) return;

                    string method = parts[0].ToUpperInvariant();
                    string path = parts[1];
                    int q = path.IndexOf('?');
                    if (q >= 0) path = path.Substring(0, q);

                    int contentLength = 0;
                    string line;
                    while (!String.IsNullOrEmpty(line = ReadLine(ns)))
                    {
                        int c = line.IndexOf(':');
                        if (c <= 0) continue;
                        string name = line.Substring(0, c).Trim().ToLowerInvariant();
                        string value = line.Substring(c + 1).Trim();
                        if (name == "content-length")
                        {
                            int.TryParse(value, out contentLength);
                        }
                    }

                    PetData.Log("bridge " + method + " " + path + " len=" + contentLength);

                    if (method == "OPTIONS")
                    {
                        Send(ns, 204, "No Content", "text/plain", "", true);
                        return;
                    }

                    if (method == "GET" && path == "/ping")
                    {
                        string body = "{\"app\":\"mochi\",\"v\":1,\"name\":\"" + JsonEscape(form.PetName) +
                                      "\",\"frames\":" + form.FrameCount + "}";
                        Send(ns, 200, "OK", "application/json; charset=utf-8", body, true);
                        return;
                    }

                    if (method == "POST" && path == "/install")
                    {
                        if (contentLength <= 0)
                        {
                            Send(ns, 411, "Length Required", "application/json", "{\"ok\":false,\"error\":\"length required\"}", true);
                            return;
                        }
                        if (contentLength > MAX_BODY)
                        {
                            Send(ns, 413, "Payload Too Large", "application/json", "{\"ok\":false,\"error\":\"too large\"}", true);
                            return;
                        }

                        byte[] buffer = new byte[contentLength];
                        int read = 0;
                        while (read < contentLength)
                        {
                            int n = ns.Read(buffer, read, contentLength - read);
                            if (n <= 0) break;
                            read += n;
                        }
                        string json = Encoding.UTF8.GetString(buffer, 0, read);

                        PetData incoming;
                        try
                        {
                            incoming = PetData.Parse(json);
                        }
                        catch (Exception ex)
                        {
                            PetData.Log("bridge reject: " + ex.Message);
                            Send(ns, 400, "Bad Request", "application/json",
                                 "{\"ok\":false,\"error\":\"" + JsonEscape(ex.Message) + "\"}", true);
                            return;
                        }

                        PetForm owner = form;
                        owner.BeginInvoke((Action)delegate { owner.ApplyPet(incoming, json); });
                        Send(ns, 200, "OK", "application/json",
                             "{\"ok\":true,\"name\":\"" + JsonEscape(incoming.Name) + "\"}", true);
                        return;
                    }

                    Send(ns, 404, "Not Found", "application/json", "{\"ok\":false,\"error\":\"not found\"}", true);
                }
            }
            catch (Exception ex)
            {
                PetData.Log("bridge handle: " + ex.Message);
            }
        }

        static string ReadLine(Stream s)
        {
            StringBuilder sb = new StringBuilder();
            int b;
            while ((b = s.ReadByte()) != -1)
            {
                if (b == '\n') return sb.ToString();
                if (b != '\r') sb.Append((char)b);
                if (sb.Length > 16384) break;
            }
            return sb.Length == 0 ? null : sb.ToString();
        }

        static void Send(NetworkStream ns, int code, string reason, string type, string body, bool allowPna)
        {
            byte[] data = Encoding.UTF8.GetBytes(body);
            StringBuilder sb = new StringBuilder();
            sb.Append("HTTP/1.1 ").Append(code).Append(' ').Append(reason).Append("\r\n");
            sb.Append("Access-Control-Allow-Origin: *\r\n");
            sb.Append("Access-Control-Allow-Methods: GET, POST, OPTIONS\r\n");
            sb.Append("Access-Control-Allow-Headers: Content-Type\r\n");
            sb.Append("Access-Control-Max-Age: 600\r\n");
            if (allowPna) sb.Append("Access-Control-Allow-Private-Network: true\r\n");
            sb.Append("Cache-Control: no-store\r\n");
            sb.Append("Content-Type: ").Append(type).Append("\r\n");
            sb.Append("Content-Length: ").Append(data.Length).Append("\r\n");
            sb.Append("Connection: close\r\n\r\n");
            byte[] head = Encoding.ASCII.GetBytes(sb.ToString());
            ns.Write(head, 0, head.Length);
            if (data.Length > 0) ns.Write(data, 0, data.Length);
            ns.Flush();
        }

        static string JsonEscape(string s)
        {
            if (s == null) return "";
            StringBuilder sb = new StringBuilder(s.Length + 8);
            foreach (char c in s)
            {
                switch (c)
                {
                    case '"': sb.Append("\\\""); break;
                    case '\\': sb.Append("\\\\"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\t': sb.Append("\\t"); break;
                    default:
                        if (c < 32) sb.Append(' ');
                        else sb.Append(c);
                        break;
                }
            }
            return sb.ToString();
        }
    }

    public static class KnownFolders
    {
        public static string Downloads()
        {
            string over = Environment.GetEnvironmentVariable("MOCHI_IMPORT_DIR");
            if (!String.IsNullOrEmpty(over) && Directory.Exists(over)) return over;
            try
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(
                    @"Software\Microsoft\Windows\CurrentVersion\Explorer\User Shell Folders"))
                {
                    if (k != null)
                    {
                        object v = k.GetValue("{374DE290-123F-4565-9164-39C4925E467B}");
                        if (v != null)
                        {
                            string p = Environment.ExpandEnvironmentVariables(Convert.ToString(v));
                            if (Directory.Exists(p)) return p;
                        }
                    }
                }
            }
            catch { }

            string d = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
            return Directory.Exists(d) ? d : null;
        }
    }
}
