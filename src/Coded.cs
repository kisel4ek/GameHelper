using System;
using System.Text;

namespace GameHelper
{
    /// <summary>
    /// Строки, которые не должны лежать в бинарнике открытым текстом:
    /// адрес AI-сервиса и внешние контакты хранятся в закодированном виде
    /// и собираются только в памяти при обращении.
    /// </summary>
    internal static class Coded
    {
        public static string Get(string payload)
        {
            if (string.IsNullOrEmpty(payload)) return string.Empty;
            try
            {
                byte[] raw = Convert.FromBase64String(payload);
                for (int i = 0; i < raw.Length; i++)
                {
                    raw[i] = (byte)(raw[i] ^ (0x5B + i));
                }
                return Encoding.UTF8.GetString(raw);
            }
            catch
            {
                return string.Empty;
            }
        }
    }
}