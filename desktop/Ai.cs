using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Text;
using System.Web.Script.Serialization;

namespace MochiDesk
{
    public class AiConfig
    {
        public string Endpoint = "https://api.deepseek.com/chat/completions";
        public string Model = "deepseek-flash";
        public string ApiKey = "";
        public bool Enabled = false;
    }

    public static class Ai
    {
        public static AiConfig Config = new AiConfig();
        static string path = "";
        static readonly JavaScriptSerializer ser = new JavaScriptSerializer();

        public static void Init(string dir)
        {
            path = Path.Combine(dir, "ai.json");
            try
            {
                if (File.Exists(path))
                {
                    var d = ser.DeserializeObject(File.ReadAllText(path, Encoding.UTF8)) as Dictionary<string, object>;
                    if (d != null)
                    {
                        if (d.ContainsKey("endpoint")) Config.Endpoint = Convert.ToString(d["endpoint"]);
                        if (d.ContainsKey("model")) Config.Model = Convert.ToString(d["model"]);
                        if (d.ContainsKey("key")) Config.ApiKey = Convert.ToString(d["key"]);
                        if (d.ContainsKey("enabled")) Config.Enabled = Convert.ToBoolean(d["enabled"]);
                    }
                }
            }
            catch (Exception ex)
            {
                PetData.Log("ai load: " + ex.Message);
            }
        }

        public static void Save()
        {
            try
            {
                var d = new Dictionary<string, object>();
                d["endpoint"] = Config.Endpoint ?? "";
                d["model"] = Config.Model ?? "";
                d["key"] = Config.ApiKey ?? "";
                d["enabled"] = Config.Enabled;
                File.WriteAllText(path, ser.Serialize(d), Encoding.UTF8);
            }
            catch (Exception ex)
            {
                PetData.Log("ai save: " + ex.Message);
            }
        }

        public static bool Ready()
        {
            return Config.Enabled && !String.IsNullOrEmpty(Config.ApiKey) && !String.IsNullOrEmpty(Config.Endpoint);
        }

        public static string Chat(string system, string user, out string error)
        {
            var body = new Dictionary<string, object>();
            body["model"] = Config.Model;
            body["temperature"] = 0;
            var msgs = new List<Dictionary<string, string>>();
            msgs.Add(new Dictionary<string, string> { { "role", "system" }, { "content", system } });
            msgs.Add(new Dictionary<string, string> { { "role", "user" }, { "content", user } });
            body["messages"] = msgs;
            return Send(body, out error);
        }

        public static string Vision(string system, string user, string imagePath, out string error)
        {
            error = "";
            try
            {
                string mime = "image/png";
                string ext = Path.GetExtension(imagePath).ToLower();
                if (ext == ".jpg" || ext == ".jpeg") mime = "image/jpeg";
                else if (ext == ".gif") mime = "image/gif";
                else if (ext == ".webp") mime = "image/webp";
                string dataUrl = "data:" + mime + ";base64," + Convert.ToBase64String(File.ReadAllBytes(imagePath));

                var body = new Dictionary<string, object>();
                body["model"] = Config.Model;
                body["temperature"] = 0;
                var msgs = new List<Dictionary<string, object>>();
                msgs.Add(new Dictionary<string, object> { { "role", "system" }, { "content", system } });
                var parts = new List<Dictionary<string, object>>();
                parts.Add(new Dictionary<string, object> { { "type", "text" }, { "text", user } });
                parts.Add(new Dictionary<string, object> { { "type", "image_url" }, { "image_url", new Dictionary<string, object> { { "url", dataUrl }, { "detail", "high" } } } });
                msgs.Add(new Dictionary<string, object> { { "role", "user" }, { "content", parts } });
                body["messages"] = msgs;
                return Send(body, out error);
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return null;
            }
        }

        static string Send(Dictionary<string, object> body, out string error)
        {
            error = "";
            try
            {
                string json = ser.Serialize(body);
                byte[] bytes = Encoding.UTF8.GetBytes(json);

                var req = (HttpWebRequest)WebRequest.Create(Config.Endpoint);
                req.Method = "POST";
                req.ContentType = "application/json; charset=utf-8";
                req.Accept = "application/json";
                req.Headers["Authorization"] = "Bearer " + Config.ApiKey;
                req.Timeout = 60000;
                req.ReadWriteTimeout = 60000;
                req.ContentLength = bytes.Length;
                using (Stream rs = req.GetRequestStream()) rs.Write(bytes, 0, bytes.Length);

                string resp;
                using (var r = (HttpWebResponse)req.GetResponse())
                using (var sr = new StreamReader(r.GetResponseStream(), Encoding.UTF8))
                {
                    resp = sr.ReadToEnd();
                }

                var root = ser.DeserializeObject(resp) as Dictionary<string, object>;
                if (root == null) { error = "empty response"; return null; }
                var choices = root.ContainsKey("choices") ? root["choices"] as object[] : null;
                if (choices == null || choices.Length == 0) { error = "no choices"; return null; }
                var c0 = choices[0] as Dictionary<string, object>;
                if (c0 == null) { error = "bad choice"; return null; }
                var msg = c0.ContainsKey("message") ? c0["message"] as Dictionary<string, object> : null;
                if (msg == null) { error = "no message"; return null; }
                return msg.ContainsKey("content") ? Convert.ToString(msg["content"]) : null;
            }
            catch (WebException wex)
            {
                try
                {
                    using (var r = wex.Response as HttpWebResponse)
                    {
                        if (r != null)
                        {
                            using (var sr = new StreamReader(r.GetResponseStream(), Encoding.UTF8))
                            {
                                string bodyText = sr.ReadToEnd();
                                error = "HTTP " + (int)r.StatusCode + ": " + bodyText;
                            }
                        }
                        else error = wex.Message;
                    }
                }
                catch { error = wex.Message; }
                return null;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return null;
            }
        }
    }
}
