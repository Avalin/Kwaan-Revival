using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;

namespace UnityEngine;

/// <summary>
/// Plays the part of Unity's main loop: starts components, updates them and runs their coroutines.
/// Everything happens on the thread that calls <see cref="Tick"/>.
/// </summary>
public static class StandInLoop
{
    private const BindingFlags AnyInstance = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

    private static readonly List<Component> s_components = new();
    private static readonly List<GameObject> s_gameObjects = new();
    private static readonly HashSet<Component> s_started = new();
    private static readonly List<Coroutine> s_coroutines = new();
    private static readonly Dictionary<(Type, string), MethodInfo> s_methods = new();

    internal static IEnumerable<Object> AllObjects => s_gameObjects.Concat<Object>(s_components);

    internal static void Register(GameObject gameObject) => s_gameObjects.Add(gameObject);

    internal static void Unregister(GameObject gameObject) => s_gameObjects.Remove(gameObject);

    internal static void Register(Component component)
    {
        s_components.Add(component);
        Invoke(component, "Awake");
    }

    internal static void Unregister(Component component)
    {
        s_components.Remove(component);
        s_started.Remove(component);
        s_coroutines.RemoveAll(c => ReferenceEquals(c.Owner, component));
    }

    internal static Coroutine StartCoroutine(MonoBehaviour owner, IEnumerator routine)
    {
        var coroutine = new Coroutine(owner, routine);
        coroutine.Advance();
        if (!coroutine.Finished)
            s_coroutines.Add(coroutine);
        return coroutine;
    }

    public static void Tick()
    {
        foreach (var component in s_components.ToArray())
        {
            if (s_started.Add(component))
                Invoke(component, "Start");
            Invoke(component, "Update");
            Invoke(component, "LateUpdate");
        }
        foreach (var coroutine in s_coroutines.ToArray())
            coroutine.Advance();
        s_coroutines.RemoveAll(c => c.Finished);
    }

    public static void Quit()
    {
        foreach (var component in s_components.ToArray())
            Invoke(component, "OnApplicationQuit");
    }

    /// <summary>Calls a method by name if the object has one with a matching number of parameters.</summary>
    internal static bool Invoke(object target, string name, params object[] args)
    {
        var key = (target.GetType(), name + "/" + args.Length);
        if (!s_methods.TryGetValue(key, out var method))
        {
            for (var type = target.GetType(); type != null && method == null; type = type.BaseType)
                method = type.GetMethods(AnyInstance | BindingFlags.DeclaredOnly)
                    .FirstOrDefault(m => m.Name == name && m.GetParameters().Length == args.Length);
            s_methods[key] = method;
        }
        if (method == null)
            return false;
        try
        {
            method.Invoke(target, args);
        }
        catch (TargetInvocationException e)
        {
            Debug.LogError($"{target.GetType().Name}.{name} failed: {e.InnerException}");
        }
        return true;
    }
}

public class YieldInstruction { }

public sealed class Coroutine : YieldInstruction
{
    private readonly IEnumerator m_routine;

    internal Coroutine(MonoBehaviour owner, IEnumerator routine)
    {
        Owner = owner;
        m_routine = routine;
    }

    internal MonoBehaviour Owner { get; }

    internal bool Finished { get; private set; }

    internal void Advance()
    {
        if (Finished || m_routine.Current is Coroutine { Finished: false })
            return;
        try
        {
            Finished = !m_routine.MoveNext();
        }
        catch (Exception e)
        {
            Finished = true;
            Debug.LogError("Coroutine failed: " + e);
        }
    }
}

public class Object
{
    private bool m_destroyed;

    public string name { get; set; } = string.Empty;

    public HideFlags hideFlags { get; set; }

    // In Unity a destroyed object compares equal to null.
    private static bool IsNull(Object o) => o is null || o.m_destroyed;

    public static bool operator ==(Object a, Object b) => IsNull(a) || IsNull(b) ? IsNull(a) && IsNull(b) : ReferenceEquals(a, b);

    public static bool operator !=(Object a, Object b) => !(a == b);

    public static Object FindObjectOfType(Type type) => FindObjectsOfType(type).FirstOrDefault();

    public static Object[] FindObjectsOfType(Type type)
    {
        var found = StandInLoop.AllObjects.Where(type.IsInstanceOfType).ToArray();
        // Callers cast the result to an array of the type they asked for, so it must really be one.
        var typed = (Object[])Array.CreateInstance(type, found.Length);
        found.CopyTo(typed, 0);
        return typed;
    }

    public static Object Instantiate(Object original, Vector3 position, Quaternion rotation) =>
        throw new NotSupportedException("The stand-in cannot copy Unity objects.");

    public static void DontDestroyOnLoad(Object target) { }

    public static void Destroy(Object target) => DestroyImmediate(target);

    public static void DestroyImmediate(Object target)
    {
        if (IsNull(target))
            return;
        if (target is GameObject gameObject)
        {
            foreach (var component in gameObject.AllComponents.ToArray())
                DestroyImmediate(component);
            StandInLoop.Unregister(gameObject);
        }
        if (target is Component single)
        {
            StandInLoop.Invoke(single, "OnDestroy");
            StandInLoop.Unregister(single);
            single.gameObject.AllComponents.Remove(single);
        }
        target.m_destroyed = true;
    }
}

public sealed class GameObject : Object
{
    [ThreadStatic] private static GameObject s_creatingFor;

    internal readonly List<Component> AllComponents = new();

    public GameObject() : this("New Game Object") { }

    public GameObject(string name, params Type[] components) : this(name)
    {
        foreach (var type in components)
            Add(type);
    }

    public GameObject(string name)
    {
        this.name = name;
        StandInLoop.Register(this);
        transform = (Transform)Add(typeof(Transform));
    }

    public Transform transform { get; }

    public bool active { get; set; } = true;

    public T AddComponent<T>() where T : Component => (T)Add(typeof(T));

    public Component AddComponent(Type type) => Add(type);

    public T GetComponent<T>() => AllComponents.OfType<T>().FirstOrDefault();

    public Component GetComponent(Type type) => AllComponents.FirstOrDefault(type.IsInstanceOfType);

    public T[] GetComponents<T>() => AllComponents.OfType<T>().ToArray();

    public void SendMessage(string methodName, SendMessageOptions options) => Send(methodName, options);

    public void SendMessage(string methodName, object value, SendMessageOptions options) => Send(methodName, options, value);

    /// <summary>The object a component belongs to. Set before the component's own constructor code runs.</summary>
    internal static GameObject TakeOwner()
    {
        var owner = s_creatingFor;
        s_creatingFor = null;
        return owner ?? throw new InvalidOperationException("Components must be made with AddComponent.");
    }

    private Component Add(Type type)
    {
        s_creatingFor = this;
        var component = (Component)Activator.CreateInstance(type, nonPublic: true);
        AllComponents.Add(component);
        StandInLoop.Register(component);
        return component;
    }

    private void Send(string methodName, SendMessageOptions options, params object[] args)
    {
        var received = false;
        foreach (var behaviour in AllComponents.OfType<MonoBehaviour>().ToArray())
            // Like Unity, also accept a method that ignores the value.
            received |= StandInLoop.Invoke(behaviour, methodName, args) || (args.Length > 0 && StandInLoop.Invoke(behaviour, methodName));
        if (!received && options == SendMessageOptions.RequireReceiver)
            Debug.LogError($"Nothing received the message {methodName}.");
    }
}

public class Component : Object
{
    protected Component() => gameObject = GameObject.TakeOwner();

    public GameObject gameObject { get; }

    public Transform transform => gameObject.transform;

    public T GetComponent<T>() => gameObject.GetComponent<T>();

    public Component GetComponent(Type type) => gameObject.GetComponent(type);

    public T[] GetComponents<T>() => gameObject.GetComponents<T>();

    // Child objects are not modelled, so only this object is searched.
    public T[] GetComponentsInChildren<T>() => gameObject.GetComponents<T>();

    public void SendMessage(string methodName, object value, SendMessageOptions options) => gameObject.SendMessage(methodName, value, options);

    public void BroadcastMessage(string methodName, object value, SendMessageOptions options) => gameObject.SendMessage(methodName, value, options);
}

public class Behaviour : Component
{
    public bool enabled { get; set; } = true;
}

public class MonoBehaviour : Behaviour
{
    public Coroutine StartCoroutine(IEnumerator routine) => StandInLoop.StartCoroutine(this, routine);
}

public class ScriptableObject : Object { }

public class Transform : Component, IEnumerable
{
    public Vector3 position { get; set; }

    public Quaternion rotation { get; set; } = Quaternion.identity;

    public Vector3 localScale { get; set; } = new(1f, 1f, 1f);

    // Parents are not modelled, so local and world values are the same.
    public Vector3 localPosition { get => position; set => position = value; }

    public Quaternion localRotation { get => rotation; set => rotation = value; }

    public Transform parent => null;

    public Transform root => this;

    public Vector3 TransformPoint(Vector3 point) => position + point;

    public Vector3 InverseTransformPoint(Vector3 point) => point - position;

    public IEnumerator GetEnumerator() => Array.Empty<Transform>().GetEnumerator();
}
