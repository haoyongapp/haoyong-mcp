using System.Globalization;

namespace HaoyongVideo.Core.Remote
{
    /// <summary>The commands the player answers on its pipe; true for those that only read.</summary>
    public static class RemoteCommands
    {
        public static readonly IReadOnlyDictionary<string, bool> Names = new Dictionary<string, bool>(StringComparer.Ordinal)
        {
            ["status"] = true, ["open"] = false, ["play"] = false, ["pause"] = false, ["seek"] = false,
            ["set_volume"] = false, ["set_speed"] = false, ["next"] = false, ["previous"] = false,
            ["select_subtitle"] = false, ["select_audio"] = false, ["set_translation"] = false,
            ["playlist"] = true, ["playlist_add"] = false, ["playlist_remove"] = false, ["playlist_clear"] = false, ["playlist_play"] = false,
            ["discover_lists"] = false, ["discover_items"] = false, ["discover_more"] = false, ["discover_search"] = false,
            ["discover_open"] = false, ["discover_uploader"] = false, ["discover_back"] = false, ["discover_control"] = false, ["discover_play"] = false,
        };
    }

    /// <summary>A command the player refused: a code, and the message's English text.</summary>
    public sealed class RemoteException(string code, string key) : Exception(key)
    {
        public string Code { get; } = code;
        public string Key { get; } = key;
    }
}

namespace HaoyongVideo.Core.Resources
{
    /// <summary>The three sentences this program says itself, in the player's languages.
    /// English is the key.</summary>
    public static class Localization
    {
        private static readonly string[] Keys =
        [
            "Haoyong Video isn't running. Open it and try again.",
            "AI control is off. In Haoyong Video, turn on Settings › General › Let AI apps control the player.",
            "Haoyong Video didn't answer. Try again.",
        ];

        private static readonly Dictionary<string, string[]> Translations = new(StringComparer.OrdinalIgnoreCase)
        {
            ["de"] = ["Haoyong Video läuft nicht. Öffne die App und versuche es erneut.", "Die KI-Steuerung ist aus. Aktiviere in Haoyong Video Einstellungen › Allgemein › KI-Apps dürfen den Player steuern.", "Haoyong Video hat nicht geantwortet. Versuche es erneut."],
            ["es"] = ["Haoyong Video no está abierto. Ábrelo e inténtalo de nuevo.", "El control por IA está desactivado. En Haoyong Video, activa Configuración › General › Permitir que las apps de IA controlen el reproductor.", "Haoyong Video no respondió. Inténtalo de nuevo."],
            ["fr"] = ["Haoyong Video n’est pas ouvert. Ouvrez-le et réessayez.", "Le contrôle par IA est désactivé. Dans Haoyong Video, activez Paramètres › Général › Autoriser les apps d’IA à contrôler le lecteur.", "Haoyong Video n’a pas répondu. Réessayez."],
            ["ja"] = ["Haoyong Video が起動していません。起動してからもう一度お試しください。", "AI による操作はオフです。Haoyong Video で 設定 › 全般 › AI アプリにプレーヤーの操作を許可 をオンにしてください。", "Haoyong Video から応答がありません。もう一度お試しください。"],
            ["ko"] = ["Haoyong Video가 실행 중이 아닙니다. 실행한 뒤 다시 시도하세요.", "AI 제어가 꺼져 있습니다. Haoyong Video에서 설정 › 일반 › AI 앱이 플레이어를 제어하도록 허용을 켜세요.", "Haoyong Video가 응답하지 않습니다. 다시 시도하세요."],
            ["pt"] = ["O Haoyong Video não está aberto. Abra-o e tente de novo.", "O controle por IA está desativado. No Haoyong Video, ative Configurações › Geral › Permitir que apps de IA controlem o player.", "O Haoyong Video não respondeu. Tente de novo."],
            ["ru"] = ["Haoyong Video не запущен. Откройте приложение и повторите попытку.", "Управление ИИ выключено. В Haoyong Video включите Параметры › Общие › Разрешить ИИ-приложениям управлять плеером.", "Haoyong Video не ответил. Повторите попытку."],
            ["zh-Hans"] = ["好用视频没有运行。请打开后重试。", "AI 控制已关闭。请在好用视频中打开 设置 › 通用 › 允许 AI 应用控制播放器。", "好用视频没有响应，请重试。"],
            ["zh-Hant"] = ["好用視頻沒有執行。請打開後再試一次。", "AI 控制已關閉。請在好用視頻中打開 設定 › 一般 › 允許 AI 應用程式控制播放器。", "好用視頻沒有回應，請再試一次。"],
        };

        public static string L(string key)
        {
            var at = Array.IndexOf(Keys, key);
            if (at < 0) return key;
            for (var culture = CultureInfo.CurrentUICulture; culture.Name.Length > 0; culture = culture.Parent)
                if (Translations.TryGetValue(culture.Name, out var found)) return found[at];
            return key;
        }
    }
}
