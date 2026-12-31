namespace HaiyuIPCTest.Infrastructure;

internal static class Check
{
    public static void That(bool condition, string title)
    {
        if (!condition)
            throw new InvalidOperationException(title);
        Console.WriteLine($"通过  {title}");
    }
}
