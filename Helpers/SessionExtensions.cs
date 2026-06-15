using Microsoft.AspNetCore.Http;
using System;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace WebApplication.Helpers
{
    public static class SessionExtensions
    {
        private static readonly JsonSerializerOptions _jsonOptions = new JsonSerializerOptions
        {
            ReferenceHandler = ReferenceHandler.Preserve, // Важно для циклических ссылок
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            WriteIndented = false,
            DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
        };

        public static void SetObject<T>(this ISession session, string key, T value)
        {
            if (value == null)
            {
                session.Remove(key);
                return;
            }

            try
            {
                var json = JsonSerializer.Serialize(value, _jsonOptions);
                session.SetString(key, json);
            }
            catch (JsonException ex)
            {
                // Логирование ошибки (в реальном приложении используйте ILogger)
                Console.WriteLine($"Ошибка сериализации в сессии для ключа '{key}': {ex.Message}");
                throw;
            }
        }

        public static T GetObject<T>(this ISession session, string key)
        {
            var json = session.GetString(key);
            if (string.IsNullOrEmpty(json))
            {
                return default(T);
            }

            try
            {
                return JsonSerializer.Deserialize<T>(json, _jsonOptions);
            }
            catch (JsonException ex)
            {
                // Логирование ошибки
                Console.WriteLine($"Ошибка десериализации из сессии для ключа '{key}': {ex.Message}");
                session.Remove(key); // Удаляем поврежденные данные
                return default(T);
            }
        }

        // Дополнительный метод для проверки наличия объекта
        public static bool ContainsObject(this ISession session, string key)
        {
            return !string.IsNullOrEmpty(session.GetString(key));
        }
    }
}