namespace BeerHere.Application.Common;

/// <summary>
/// A short-lived memory of things that are read often and change rarely, so a busy app does not ask the database the same question
/// over and over. Entries live for the time they are given, and a whole group can be dropped at once when its data changes.
/// Never use it for anything that has to take effect at once for safety: who is a friend, who is blocked, who may see what.
/// </summary>
public interface IReadCache
{
    /// <summary>Returns the remembered value, or makes it with <paramref name="factory"/> and remembers it. Several askers at once share one run of the factory.</summary>
    Task<T> GetOrAddAsync<T>(string group, string key, TimeSpan ttl, Func<Task<T>> factory);

    bool TryGet<T>(string group, string key, out T value);

    void Set<T>(string group, string key, T value, TimeSpan ttl);

    /// <summary>Forgets everything in the group.</summary>
    void Invalidate(string group);
}
