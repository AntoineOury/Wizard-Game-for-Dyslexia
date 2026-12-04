using System;
using System.Collections.Generic;
using System.Text;
using OtherwiseLabs.CreatureGame;
using UnityEngine;
#if UNITY_WEBGL && !UNITY_EDITOR
using System.Runtime.InteropServices;
#elif UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
using UnityEngine.Windows.Speech;
#endif

namespace OtherwiseLabs.IsoPuzzle
{
    /// <summary>
    /// The Iso Puzzle's ears. Listens for a set of spoken PHRASES, each mapped
    /// to a TOKEN: a letter ("bee" -> "B") or a digraph sound ("shh" -> "SH").
    /// Built on the same backends as the Creature Game's VoiceLetterListener,
    /// whose spoken-letter table it reuses: in browser builds the Web Speech
    /// API (Plugins/WebGL/WebSpeech.jslib; Chrome, Edge, Safari), on Windows
    /// Unity's keyword recognizer. Elsewhere IsSupported is false and the game
    /// skips the speaking steps.
    ///
    /// Its own component rather than VoiceLetterListener because digraph
    /// sounds need phrases that listener does not know, and its letter-only
    /// event cannot report them.
    /// </summary>
    public class IsoSpeech : MonoBehaviour
    {
        /// <summary>A phrase matched a token: (token, what was heard).</summary>
        public event Action<string, string> Heard;
        /// <summary>Speech was heard but matched nothing listened for.</summary>
        public event Action<string> HeardOther;

        public string language = "en-US";
        /// <summary>
        /// The token the game hopes to hear. When the browser offers several
        /// guesses for one utterance ("en", "em"...), a guess matching this
        /// wins over an earlier guess matching some other token.
        /// </summary>
        public string Preferred { get; set; }
        public bool IsListening { get; private set; }
        public string StatusReport { get; private set; } = "";

        readonly Dictionary<string, string> _phraseToToken = new Dictionary<string, string>();

        // ------------------------------------------------------------------
        // What to listen for
        // ------------------------------------------------------------------

        /// <summary>Phrases for every letter (names and sounds), so a WRONG letter is heard as that letter.</summary>
        public static Dictionary<string, string> AllLetterPhrases()
        {
            var map = new Dictionary<string, string>();
            for (char c = 'A'; c <= 'Z'; c++)
                foreach (string form in VoiceLetterListener.SpokenFormsFor(c))
                    if (!map.ContainsKey(form)) map[form] = c.ToString();
            return map;
        }

        /// <summary>Phrases for one digraph's sound ("sh", "shh", "ship"...).</summary>
        public static Dictionary<string, string> DigraphPhrases(string digraph)
        {
            var map = new Dictionary<string, string>();
            foreach (string form in IsoDigraphs.SpokenFormsFor(digraph))
                if (!map.ContainsKey(form)) map[form] = digraph;
            return map;
        }

        // ------------------------------------------------------------------
        // Backends
        // ------------------------------------------------------------------

#if UNITY_WEBGL && !UNITY_EDITOR
        [DllImport("__Internal")] static extern int OtherwiseSpeech_IsSupported();
        [DllImport("__Internal")] static extern void OtherwiseSpeech_Start(string language);
        [DllImport("__Internal")] static extern void OtherwiseSpeech_Stop();
        [DllImport("__Internal")] static extern string OtherwiseSpeech_Poll();

        string _lastPayload;
        float _lastPayloadAt;

        public bool IsSupported
        {
            get
            {
                try { return OtherwiseSpeech_IsSupported() == 1; }
                catch (Exception) { return false; }
            }
        }

        public void Listen(Dictionary<string, string> phrases)
        {
            StopListening();
            SetPhrases(phrases);
            if (!IsSupported) { SetStatus("This browser can't listen. Try Chrome, Edge or Safari."); return; }
            IsListening = true;
            SetStatus("Waking the microphone... (say Allow if the browser asks)");
            OtherwiseSpeech_Start(language);
        }

        public void StopListening()
        {
            if (IsListening) OtherwiseSpeech_Stop();
            IsListening = false;
        }

        void Update()
        {
            if (!IsListening) return;
            string message;
            while (!string.IsNullOrEmpty(message = OtherwiseSpeech_Poll()))
            {
                if (message.StartsWith("R:", StringComparison.Ordinal)) HandlePayload(message.Substring(2));
                else if (message == "S:listening") SetStatus("Listening...");
                else if (message.StartsWith("E:", StringComparison.Ordinal)) HandleError(message.Substring(2));
            }
        }

        void HandlePayload(string payload)
        {
            // Some mobile recognizers send the same final result twice.
            if (payload == _lastPayload && Time.unscaledTime - _lastPayloadAt < 1f) return;
            _lastPayload = payload;
            _lastPayloadAt = Time.unscaledTime;

            string[] alternatives = payload.Split('\t');
            if (!string.IsNullOrEmpty(Preferred))
                foreach (string alternative in alternatives)
                    if (TryMatch(alternative, out string preferred) && preferred == Preferred) { Report(preferred, alternative.Trim()); return; }
            foreach (string alternative in alternatives)
                if (TryMatch(alternative, out string token)) { Report(token, alternative.Trim()); return; }
            SetStatus($"Heard \"{alternatives[0].Trim()}\"");
            HeardOther?.Invoke(alternatives[0].Trim());
        }

        void HandleError(string code)
        {
            switch (code)
            {
                case "not-allowed":
                case "service-not-allowed":
                    SetStatus("The microphone is blocked. Allow it from the icon by the address bar.");
                    break;
                case "audio-capture": SetStatus("No microphone found."); break;
                case "network": SetStatus("Speech needs the internet. Check the connection."); break;
                case "no-speech":
                case "aborted": break;
                default: SetStatus("Speech error: " + code); break;
            }
        }

        void OnDestroy() => StopListening();
#elif UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
        KeywordRecognizer _recognizer;

        public bool IsSupported
        {
            get
            {
                try { return PhraseRecognitionSystem.isSupported; }
                catch (Exception) { return false; }
            }
        }

        public void Listen(Dictionary<string, string> phrases)
        {
            StopListening();
            SetPhrases(phrases);
            if (!IsSupported || _phraseToToken.Count == 0) { SetStatus("Windows speech recognition is unavailable."); return; }
            try
            {
                var keys = new string[_phraseToToken.Count];
                _phraseToToken.Keys.CopyTo(keys, 0);
                _recognizer = new KeywordRecognizer(keys, ConfidenceLevel.Low);
                _recognizer.OnPhraseRecognized += args =>
                {
                    if (TryMatch(args.text, out string token)) Report(token, args.text);
                };
                _recognizer.Start();
                IsListening = _recognizer.IsRunning;
                SetStatus(IsListening ? "Listening..." : "The recognizer did not start.");
            }
            catch (Exception exception)
            {
                SetStatus("Speech failed to start: " + exception.Message);
                StopListening();
            }
        }

        public void StopListening()
        {
            IsListening = false;
            if (_recognizer == null) return;
            if (_recognizer.IsRunning) _recognizer.Stop();
            _recognizer.Dispose();
            _recognizer = null;
        }

        void OnDestroy() => StopListening();
#else
        public bool IsSupported => false;

        public void Listen(Dictionary<string, string> phrases)
        {
            SetPhrases(phrases);
            SetStatus("Speech needs a browser (WebGL) or Windows build.");
        }

        public void StopListening() => IsListening = false;
#endif

        // ------------------------------------------------------------------
        // Matching
        // ------------------------------------------------------------------

        void SetPhrases(Dictionary<string, string> phrases)
        {
            _phraseToToken.Clear();
            foreach (var pair in phrases) _phraseToToken[Normalize(pair.Key)] = pair.Value;
        }

        void Report(string token, string heard)
        {
            SetStatus($"Heard \"{heard}\"");
            Heard?.Invoke(token, heard);
        }

        /// <summary>
        /// Exact phrase first; otherwise a listened-for phrase standing as its
        /// own word in a short (two or three word) utterance, like "the letter
        /// b" or "sh sh", so background chatter does not count.
        /// </summary>
        bool TryMatch(string phrase, out string token)
        {
            token = null;
            string normalized = Normalize(phrase);
            if (string.IsNullOrEmpty(normalized)) return false;
            if (_phraseToToken.TryGetValue(normalized, out token)) return true;
            string[] words = normalized.Split(' ');
            if (words.Length < 2 || words.Length > 3) return false;
            foreach (string word in words)
                if (_phraseToToken.TryGetValue(word, out token)) return true;
            return false;
        }

        static string Normalize(string phrase)
        {
            var builder = new StringBuilder(phrase.Length);
            foreach (char c in phrase)
            {
                if (char.IsLetter(c)) builder.Append(char.ToLowerInvariant(c));
                else if (char.IsWhiteSpace(c) && builder.Length > 0 && builder[builder.Length - 1] != ' ') builder.Append(' ');
            }
            return builder.ToString().TrimEnd();
        }

        void SetStatus(string status)
        {
            if (status == StatusReport) return;
            StatusReport = status;
            Debug.Log("[IsoSpeech] " + status);
        }
    }
}
