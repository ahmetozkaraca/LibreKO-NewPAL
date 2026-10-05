using System;
using System.Collections.Generic;
using Godot;
using LibreKO.Plugins;

namespace LibreKO;

public partial class World
{
    private sealed class PluginHooks
    {
        private readonly List<Action> _undo = new();
        private readonly Action _fire;

        public PluginHooks(World w, GameFeed feed) => _fire = () => w.PluginNotify(feed);

        public void On(Action<Action> add, Action<Action> remove)
        {
            Action h = _fire;
            Track(() => add(h), () => remove(h));
        }

        public void On<T>(Action<Action<T>> add, Action<Action<T>> remove)
        {
            Action<T> h = _ => _fire();
            Track(() => add(h), () => remove(h));
        }

        public void On<T1, T2>(Action<Action<T1, T2>> add, Action<Action<T1, T2>> remove)
        {
            Action<T1, T2> h = (_, _) => _fire();
            Track(() => add(h), () => remove(h));
        }

        public void On<T1, T2, T3>(Action<Action<T1, T2, T3>> add, Action<Action<T1, T2, T3>> remove)
        {
            Action<T1, T2, T3> h = (_, _, _) => _fire();
            Track(() => add(h), () => remove(h));
        }

        public void On<T1, T2, T3, T4>(Action<Action<T1, T2, T3, T4>> add, Action<Action<T1, T2, T3, T4>> remove)
        {
            Action<T1, T2, T3, T4> h = (_, _, _, _) => _fire();
            Track(() => add(h), () => remove(h));
        }

        public void On<T1, T2, T3, T4, T5>(Action<Action<T1, T2, T3, T4, T5>> add,
            Action<Action<T1, T2, T3, T4, T5>> remove)
        {
            Action<T1, T2, T3, T4, T5> h = (_, _, _, _, _) => _fire();
            Track(() => add(h), () => remove(h));
        }

        public void Visibility(GodotObject node)
        {
            var callable = Callable.From(_fire);
            Track(() => node.Connect(CanvasItem.SignalName.VisibilityChanged, callable), () =>
            {
                if (GodotObject.IsInstanceValid(node) && node.IsConnected(CanvasItem.SignalName.VisibilityChanged, callable))
                    node.Disconnect(CanvasItem.SignalName.VisibilityChanged, callable);
            });
        }

        public void Track(Action subscribe, Action unsubscribe)
        {
            subscribe();
            _undo.Add(unsubscribe);
        }

        public void Clear()
        {
            foreach (var undo in _undo) undo();
            _undo.Clear();
        }
    }
}
