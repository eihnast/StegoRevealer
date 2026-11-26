using StegoRevealer.StegoCore.ImageHandlerLib;

namespace StegoRevealer.StegoCore.CommonLib;

// Сессия анализа, существующая в рамках контекста потока, предоставляет единые для сессии кэш и блокеры изменений изображений
public sealed class AnalysisSession : IDisposable
{
    // Храним текущую сессию в рамках контекста потока
    private static readonly AsyncLocal<AnalysisSession?> _currentSession = new();

    private readonly AnalysisSession? _previous;  // Для корневой сессии null, для вложенной - ссылка на текущую на момент создания
    // После освобождения сессии восстанавливается в качестве текущей предыдущая сессия (если была) или null (если была корневая)

    private readonly Dictionary<object, Lazy<object>> _cache = new();
    private readonly Dictionary<ScImage, IDisposable> _imagesBlockers = new();

    private readonly CancellationToken _token;
    private int _disposed;

    public static CancellationToken CancellationToken => _currentSession.Value?._token ?? default;

    internal static bool IsActive => _currentSession.Value is not null;


    private AnalysisSession(CancellationToken token)
    {
        _previous = _currentSession.Value;
        _token = token;
        _currentSession.Value = this;
    }


    // Создание новой сессии, предыдущую активную запоминаем
    // Позволяет создать вложенную сессию с собственным кэшом и блокерами
    public static AnalysisSession Begin(CancellationToken token = default) => new(token);

    // Присоединение к текущей сессии, если она есть, иначе создаём новую
    public static IDisposable Enter(ImageHandler image)
    {
        // Если нет активной сессии - будет создана новая и возвращена;
        // иначе (используется существующая сессия) вернём заглушку EmptyScope (вложенный using не освободит текущую сессию)
        // Т.е. позволяет использовать данные текущей сессии, но не управляет её освобождением, если она создана ранее
        bool isSessionCreator = _currentSession.Value is null;
        var session = _currentSession.Value ?? new AnalysisSession(default);

        try
        {
            session._token.ThrowIfCancellationRequested();
            session.AddImageBlocker(image.GetScImage());
            return isSessionCreator ? session : EmptyScope.Instance;
        }
        catch
        {
            if (isSessionCreator)
                session.Dispose();
            throw;
        }
    }

    // Добавляет блокировку изображения (от текущей сессии)
    private void AddImageBlocker(ScImage image)
    {
        lock (_cache)
        {
            ObjectDisposedException.ThrowIf(_disposed != 0, nameof(AnalysisSession));
            if (!_imagesBlockers.ContainsKey(image))
                _imagesBlockers.Add(image, image.CreateBlocker());
        }
    }

    // Получение или добавление данных в кэше
    internal static T GetOrCreateCachedValue<T>(ScImage image, object key, Func<T> create)
        where T : notnull
    {
        var session = _currentSession.Value;
        if (session is null)  // Сессии нет - просто выполняем
            return create();

        session.AddImageBlocker(image);

        Lazy<object> value;
        lock (session._cache)
        {
            var fullKey = (image, key);
            if (!session._cache.TryGetValue(fullKey, out value!))
            {
                value = new Lazy<object>(() => create(), LazyThreadSafetyMode.ExecutionAndPublication);
                session._cache.Add(fullKey, value);
            }
        }

        return (T)value.Value;
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
            return;

        foreach (var blocker in _imagesBlockers.Values)
            blocker.Dispose();

        _imagesBlockers.Clear();
        _cache.Clear();

        _currentSession.Value = _previous;
    }


    private sealed class EmptyScope : IDisposable
    {
        internal static readonly EmptyScope Instance = new();
        public void Dispose() { }
    }
}
