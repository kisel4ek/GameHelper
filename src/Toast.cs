using System;

namespace GameHelper
{
    /// <summary>Глобальный канал коротких уведомлений: любой код сообщает действие,
    /// MainForm показывает плашку в углу. Работает из любого места приложения.</summary>
    internal static class Toast
    {
        public static event Action<string> Raised;

        public static void Show(string text)
        {
            if (string.IsNullOrEmpty(text)) return;
            Action<string> handler = Raised;
            if (handler != null) handler(text);
        }
    }
}
