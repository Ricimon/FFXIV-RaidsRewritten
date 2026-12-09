using Flecs.NET.Core;
using RaidsRewritten.Game;
using RaidsRewritten.Scripts.Components;

namespace RaidsRewritten.Scripts.Systems;

public class PropSystem : ISystem
{
    public void Register(World world)
    {
        world.System<Prop, Position, FullRotation, Scale>()
            .DetectChanges()
            .Each((Iter it, int i, ref Prop prop, ref Position position, ref FullRotation rotation, ref Scale scale) =>
            {
                if (prop.PropObject == null)
                {
                    prop.PropObject = new();
                    prop.PropObject.Create(prop.Path);
                    prop.PropObject.SetTransform(position.Value, rotation.Value, scale.Value);
                }
                else if (it.Changed())
                {
                    prop.PropObject.SetTransform(position.Value, rotation.Value, scale.Value);
                }    
            });

        world.Observer<Prop>()
            .Event(Ecs.OnRemove)
            .Each((Entity e, ref Prop _) =>
            {
                var prop = e.Get<Prop>();
                prop.PropObject?.Destroy();
            });
    }
}
