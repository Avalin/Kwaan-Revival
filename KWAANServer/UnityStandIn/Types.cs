using System;
using System.Collections;

namespace UnityEngine;

// Only the parts of Unity that uLobby, uLink, uGameDB, Jboy and CoreCommon refer to.
// Things a server has no use for (animation, physics bodies, asset files) exist so the
// libraries can load, and throw if something really calls them.

public static class Application
{
    public static bool isEditor => false;

    public static bool isPlaying => true;

    public static bool webSecurityEnabled => false;

    // The version the game was built with.
    public static string unityVersion => "5.3.5f1";

    public static RuntimePlatform platform => OperatingSystem.IsWindows() ? RuntimePlatform.WindowsPlayer : RuntimePlatform.LinuxPlayer;

    public static SystemLanguage systemLanguage => SystemLanguage.English;

    public static bool runInBackground { get; set; } = true;
}

public static class Debug
{
    /// <summary>Receives every line the libraries log. Goes to the console unless replaced.</summary>
    public static Action<string, string> Output { get; set; } = (level, text) => Console.WriteLine($"[{level}] {text}");

    public static void Log(object message) => Output("library", $"{message}");

    public static void Log(object message, Object context) => Log(message);

    public static void LogWarning(object message) => Output("library warning", $"{message}");

    public static void LogWarning(object message, Object context) => LogWarning(message);

    public static void LogError(object message) => Output("library ERROR", $"{message}");

    public static void LogError(object message, Object context) => LogError(message);
}

public static class Mathf
{
    public static int Clamp(int value, int min, int max) => value < min ? min : value > max ? max : value;

    public static float Abs(float value) => Math.Abs(value);
}

public static class Random
{
    private static System.Random s_random = new();

    public static int seed { set => s_random = new System.Random(value); }

    public static int Range(int min, int max) => min >= max ? min : s_random.Next(min, max);
}

public static class Physics
{
    public static Vector3 gravity => new(0f, -9.81f, 0f);
}

public static class Resources
{
    public static Object Load(string path) => null;

    public static Object Load(string path, Type type) => null;
}

public static class Network
{
    public static NetworkPlayer player => default;

    public static bool HavePublicAddress() => false;
}

public struct NetworkPlayer
{
    public string guid => string.Empty;
}

public struct NetworkViewID { }

public struct Vector2
{
    public float x;
    public float y;

    public Vector2(float x, float y)
    {
        this.x = x;
        this.y = y;
    }
}

public struct Vector3
{
    public float x;
    public float y;
    public float z;

    public Vector3(float x, float y, float z)
    {
        this.x = x;
        this.y = y;
        this.z = z;
    }

    public static Vector3 zero => default;

    public float sqrMagnitude => x * x + y * y + z * z;

    public static Vector3 operator +(Vector3 a, Vector3 b) => new(a.x + b.x, a.y + b.y, a.z + b.z);

    public static Vector3 operator -(Vector3 a, Vector3 b) => new(a.x - b.x, a.y - b.y, a.z - b.z);

    public static Vector3 operator *(Vector3 a, float d) => new(a.x * d, a.y * d, a.z * d);
}

public struct Vector4
{
    public float x;
    public float y;
    public float z;
    public float w;

    public Vector4(float x, float y, float z, float w)
    {
        this.x = x;
        this.y = y;
        this.z = z;
        this.w = w;
    }
}

public struct Quaternion
{
    public float x;
    public float y;
    public float z;
    public float w;

    public Quaternion(float x, float y, float z, float w)
    {
        this.x = x;
        this.y = y;
        this.z = z;
        this.w = w;
    }

    public static Quaternion identity => new(0f, 0f, 0f, 1f);

    public Vector3 eulerAngles
    {
        get => throw StandIn.Unsupported("Quaternion.eulerAngles");
        set => throw StandIn.Unsupported("Quaternion.eulerAngles");
    }

    public static Quaternion Inverse(Quaternion q) => new(-q.x, -q.y, -q.z, q.w);

    public static float Angle(Quaternion a, Quaternion b)
    {
        var dot = Math.Min(Math.Abs(a.x * b.x + a.y * b.y + a.z * b.z + a.w * b.w), 1f);
        return (float)(Math.Acos(dot) * 2.0 * 180.0 / Math.PI);
    }

    public static Quaternion operator *(Quaternion a, Quaternion b) => new(
        a.w * b.x + a.x * b.w + a.y * b.z - a.z * b.y,
        a.w * b.y + a.y * b.w + a.z * b.x - a.x * b.z,
        a.w * b.z + a.z * b.w + a.x * b.y - a.y * b.x,
        a.w * b.w - a.x * b.x - a.y * b.y - a.z * b.z);
}

public struct Color
{
    public float r;
    public float g;
    public float b;
    public float a;

    public Color(float r, float g, float b, float a)
    {
        this.r = r;
        this.g = g;
        this.b = b;
        this.a = a;
    }

    public static Color black => new(0f, 0f, 0f, 1f);

    public static Color white => new(1f, 1f, 1f, 1f);

    public static Color red => new(1f, 0f, 0f, 1f);

    public static Color green => new(0f, 1f, 0f, 1f);

    public static bool operator ==(Color x, Color y) => x.r == y.r && x.g == y.g && x.b == y.b && x.a == y.a;

    public static bool operator !=(Color x, Color y) => !(x == y);
}

public struct Rect
{
    public float x;
    public float y;
    public float width;
    public float height;

    public bool Contains(Vector2 point) => point.x >= x && point.x < x + width && point.y >= y && point.y < y + height;
}

public class Texture : Object
{
    public int width => throw StandIn.Unsupported("Texture");

    public int height => throw StandIn.Unsupported("Texture");
}

public class Texture2D : Texture
{
    public Color GetPixel(int x, int y) => throw StandIn.Unsupported("Texture2D");
}

public class TextAsset : Object
{
    public string text => string.Empty;
}

public class Rigidbody : Component
{
    public bool useGravity => false;

    public Vector3 position { get; set; }

    public Quaternion rotation { get; set; } = Quaternion.identity;

    public Vector3 velocity { get; set; }

    public Vector3 angularVelocity { get; set; }
}

public class Animation : Behaviour, IEnumerable
{
    public IEnumerator GetEnumerator() => Array.Empty<AnimationState>().GetEnumerator();
}

public class AnimationState
{
    public bool enabled { get; set; }

    public float speed { get; set; }

    public float time { get; set; }

    public float weight { get; set; }
}

public class AssetBundle : Object
{
    public static AssetBundleCreateRequest LoadFromMemoryAsync(byte[] binary) => throw StandIn.Unsupported("AssetBundle");

    public Object[] LoadAll(Type type) => throw StandIn.Unsupported("AssetBundle");
}

public class AssetBundleCreateRequest : YieldInstruction
{
    public AssetBundle assetBundle => throw StandIn.Unsupported("AssetBundle");
}

/// <summary>
/// A web request that is never sent. uLink only uses it to report its start-up to Google Analytics,
/// and a private server should not do that.
/// </summary>
public class WWW
{
    public WWW(string url) { }

    public bool isDone => true;

    public byte[] bytes => Array.Empty<byte>();

    public static string EscapeURL(string text) => Uri.EscapeDataString(text ?? string.Empty);

    public static WWW LoadFromCacheOrDownload(string url, int version) => throw StandIn.Unsupported("WWW.LoadFromCacheOrDownload");
}

internal static class StandIn
{
    internal static NotSupportedException Unsupported(string what) => new($"{what} is not available outside Unity.");
}

public enum RuntimePlatform
{
    OSXEditor = 0,
    OSXPlayer = 1,
    WindowsPlayer = 2,
    OSXWebPlayer = 3,
    OSXDashboardPlayer = 4,
    WindowsWebPlayer = 5,
    WindowsEditor = 7,
    IPhonePlayer = 8,
    Android = 11,
    LinuxPlayer = 13,
}

public enum SystemLanguage
{
    English = 10,
}

public enum SendMessageOptions
{
    RequireReceiver = 0,
    DontRequireReceiver = 1,
}

[Flags]
public enum HideFlags
{
    None = 0,
    HideInHierarchy = 1,
    HideInInspector = 2,
    DontSaveInEditor = 4,
    NotEditable = 8,
}

/// <summary>Marks a method that the other side may call.</summary>
[AttributeUsage(AttributeTargets.Method)]
public sealed class RPC : Attribute { }

[AttributeUsage(AttributeTargets.Class)]
public sealed class AddComponentMenu : Attribute
{
    public AddComponentMenu(string menuName) { }
}

public sealed class ExecuteInEditMode : Attribute { }

public sealed class HideInInspector : Attribute { }

public sealed class SerializeField : Attribute { }

public sealed class UnityAPICompatibilityVersionAttribute : Attribute
{
    public UnityAPICompatibilityVersionAttribute(string version) { }
}
