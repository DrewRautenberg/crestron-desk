using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace Desk
{
    /// <summary>A Home Assistant scene shown on the lighting page.</summary>
    public sealed class Scene
    {
        public Scene(string name, string entityId)
        {
            Name = name;
            EntityId = entityId;
        }

        public string Name { get; }
        public string EntityId { get; }   // e.g. scene.chill
    }

    /// <summary>
    /// Activates Home Assistant scenes over its REST API, and works out which of them was used last.
    /// No Crestron parts, so it's compiled into the tests.
    /// </summary>
    public sealed class HomeAssistant : IDisposable
    {
        public const string NoTokenStatus = "No token: set one with hatoken on the processor console";

        private readonly HttpClient _http;
        private readonly IReadOnlyList<Scene> _scenes;
        private readonly object _lock = new object();
        private string _token;
        private int _refreshing;

        public HomeAssistant(string baseUrl, IReadOnlyList<Scene> scenes, string token, HttpMessageHandler handler = null)
        {
            _http = handler == null ? new HttpClient() : new HttpClient(handler);
            _http.BaseAddress = new Uri(baseUrl.TrimEnd('/') + "/");
            _http.Timeout = TimeSpan.FromSeconds(10);
            _scenes = scenes;
            Token = token;
        }

        /// <summary>A long-lived access token from Home Assistant. Null or blank means none.</summary>
        public string Token
        {
            get { lock (_lock) return _token; }
            set { lock (_lock) _token = string.IsNullOrWhiteSpace(value) ? null : value.Trim(); }
        }

        public bool IsOnline { get; private set; }
        public string Status { get; private set; } = "Not checked yet";
        /// <summary>The listed scene activated most recently, from anywhere (1-based), or 0 if none has been.</summary>
        public int ActiveScene { get; private set; }

        /// <summary>Raised when IsOnline, Status or ActiveScene changes. May be raised on any thread.</summary>
        public event Action Changed;

        /// <summary>Turn on scene N (1-based). True if Home Assistant accepted it.</summary>
        public async Task<bool> ActivateSceneAsync(int scene)
        {
            if (scene < 1 || scene > _scenes.Count)
                return false;
            string token = Token;
            if (token == null)
            {
                Update(false, NoTokenStatus, ActiveScene);
                return false;
            }

            var body = JsonSerializer.Serialize(new Dictionary<string, string> { ["entity_id"] = _scenes[scene - 1].EntityId });
            try
            {
                using (var request = NewRequest(HttpMethod.Post, "api/services/scene/turn_on", token))
                {
                    request.Content = new StringContent(body, Encoding.UTF8, "application/json");
                    using (var response = await _http.SendAsync(request).ConfigureAwait(false))
                    {
                        if (!response.IsSuccessStatusCode)
                        {
                            Update(false, Describe(response), ActiveScene);
                            return false;
                        }
                    }
                }
            }
            catch (Exception e)
            {
                Update(false, "Can't reach Home Assistant: " + e.Message, ActiveScene);
                return false;
            }

            Update(true, "Connected", scene);
            return true;
        }

        /// <summary>Check the connection and find the scene used last. Skipped if a refresh is already running.</summary>
        public async Task RefreshAsync()
        {
            if (Interlocked.Exchange(ref _refreshing, 1) == 1)
                return;
            try
            {
                string token = Token;
                if (token == null)
                {
                    Update(false, NoTokenStatus, 0);
                    return;
                }

                var latest = DateTimeOffset.MinValue;
                int active = 0;
                var missing = new List<string>();
                for (int i = 0; i < _scenes.Count; i++)
                {
                    using (var request = NewRequest(HttpMethod.Get, "api/states/" + _scenes[i].EntityId, token))
                    using (var response = await _http.SendAsync(request).ConfigureAwait(false))
                    {
                        if (response.StatusCode == HttpStatusCode.NotFound)
                        {
                            missing.Add(_scenes[i].EntityId);
                            continue;
                        }
                        if (!response.IsSuccessStatusCode)
                        {
                            Update(false, Describe(response), 0);
                            return;
                        }

                        // A scene's state is when it was last activated, or "unknown" if it never has been.
                        string json = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
                        if (TryReadActivated(json, out var when) && when > latest)
                        {
                            latest = when;
                            active = i + 1;
                        }
                    }
                }

                Update(true, missing.Count == 0 ? "Connected" : "Not in Home Assistant: " + string.Join(", ", missing), active);
            }
            catch (Exception e)
            {
                Update(false, "Can't reach Home Assistant: " + e.Message, 0);
            }
            finally
            {
                Interlocked.Exchange(ref _refreshing, 0);
            }
        }

        private static HttpRequestMessage NewRequest(HttpMethod method, string path, string token)
        {
            var request = new HttpRequestMessage(method, path);
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            return request;
        }

        private static string Describe(HttpResponseMessage response)
        {
            if (response.StatusCode == HttpStatusCode.Unauthorized || response.StatusCode == HttpStatusCode.Forbidden)
                return "Home Assistant rejected the token";
            return $"Home Assistant replied {(int)response.StatusCode} {response.ReasonPhrase}";
        }

        private static bool TryReadActivated(string json, out DateTimeOffset when)
        {
            when = default;
            try
            {
                using (var doc = JsonDocument.Parse(json))
                {
                    return doc.RootElement.TryGetProperty("state", out var state)
                        && state.ValueKind == JsonValueKind.String
                        && DateTimeOffset.TryParse(state.GetString(), System.Globalization.CultureInfo.InvariantCulture,
                            System.Globalization.DateTimeStyles.None, out when);
                }
            }
            catch (JsonException)
            {
                return false;
            }
        }

        private void Update(bool online, string status, int active)
        {
            bool changed;
            lock (_lock)
            {
                changed = online != IsOnline || status != Status || active != ActiveScene;
                IsOnline = online;
                Status = status;
                ActiveScene = active;
            }
            if (changed)
                Changed?.Invoke();
        }

        public void Dispose() => _http.Dispose();
    }
}
