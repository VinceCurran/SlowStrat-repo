using System.Collections.Generic;
using System.Linq;

namespace SlackStrategyGame.GameLogic;

public class EntityRegistry
{
    private readonly Dictionary<string, Entity> _entities = new();
    private readonly List<Entity> _spawned = new();

    public void Register(Entity entity) => _entities[entity.Id] = entity;

    // Registers an entity created while handling an event, so GameEngine can log it.
    public void Spawn(Entity entity)
    {
        Register(entity);
        _spawned.Add(entity);
    }

    // Returns entities spawned since the last call, and clears the buffer.
    public IReadOnlyList<Entity> TakeSpawned()
    {
        var snapshot = new List<Entity>(_spawned);
        _spawned.Clear();
        return snapshot;
    }

    public void Remove(string id) => _entities.Remove(id);

    public Entity? Get(string id) => _entities.TryGetValue(id, out var e) ? e : null;
    public T? Get<T>(string id) where T : Entity => Get(id) as T;

    public IEnumerable<Entity> All() => _entities.Values;
    public IEnumerable<T> AllOf<T>() where T : Entity => _entities.Values.OfType<T>();
}
