namespace Vorcyc.Mathematics.Framework.Utilities;

/// <summary>
/// Provides extension methods that print values to the console.
/// </summary>
public static class PrintHelper
{
    /// <summary>
    /// Writes the array to the console as a comma-separated list enclosed in brackets, then ends the line.
    /// </summary>
    /// <typeparam name="T">The type of the elements in the array.</typeparam>
    /// <param name="array">The array to print.</param>
    /// <param name="elementColor">The console color used for the elements. The default is <see cref="ConsoleColor.Red"/>.</param>
    public static void PrintLine<T>(this T[] array, ConsoleColor elementColor = ConsoleColor.Red)
    {
        Console.Write('[');
        array.Each((index, item) =>
        {
            Console.ForegroundColor = elementColor;
            Console.Write(item.ToString());
            Console.ResetColor();
            if (index < array.Length - 1)
                Console.Write(',');
        });
        Console.WriteLine(']');
    }

    /// <summary>
    /// Writes the sequence to the console as a comma-separated list enclosed in brackets, then ends the line.
    /// </summary>
    /// <typeparam name="T">The type of the elements in the sequence.</typeparam>
    /// <param name="array">The sequence to print.</param>
    /// <param name="elementColor">The console color used for the elements. The default is <see cref="ConsoleColor.Red"/>.</param>
    public static void PrintLine<T>(this IEnumerable<T> array, ConsoleColor elementColor = ConsoleColor.Red)
    {
        Console.Write('[');
        array.Each((index, item) =>
        {
            Console.ForegroundColor = elementColor;
            Console.Write(item.ToString());
            Console.ResetColor();
            if (index < array.Count() - 1)
                Console.Write(',');
        });
        Console.WriteLine(']');
    }

    /// <summary>
    /// Writes the span to the console as a comma-separated list enclosed in brackets, then ends the line.
    /// </summary>
    /// <typeparam name="T">The type of the elements in the span.</typeparam>
    /// <param name="array">The <see cref="Span{T}"/> to print.</param>
    /// <param name="elementColor">The console color used for the elements. The default is <see cref="ConsoleColor.Red"/>.</param>
    public static void PrintLine<T>(this scoped Span<T> array, ConsoleColor elementColor = ConsoleColor.Red)
    {
        Console.Write('[');
        for (int i = 0; i < array.Length; i++)
        {
            Console.ForegroundColor = elementColor;
            Console.Write(array[i].ToString());
            Console.ResetColor();
            if (i < array.Length - 1)
                Console.Write(',');
        }
        Console.WriteLine(']');
    }

    /// <summary>
    /// Writes the object to the console without ending the line.
    /// </summary>
    /// <param name="obj">The object to print.</param>
    /// <param name="foreground">The console color used for the text. The default is <see cref="ConsoleColor.Gray"/>.</param>
    public static void Print(this object obj, ConsoleColor foreground = ConsoleColor.Gray)
    {
        Console.ForegroundColor = foreground;
        Console.Write(obj);
        Console.ResetColor();
    }

    /// <summary>
    /// Writes the string to the console without ending the line.
    /// </summary>
    /// <param name="obj">The string to print.</param>
    /// <param name="foreground">The console color used for the text. The default is <see cref="ConsoleColor.Gray"/>.</param>
    public static void Print(this string obj, ConsoleColor foreground = ConsoleColor.Gray)
    {
        Console.ForegroundColor = foreground;
        Console.Write(obj);
        Console.ResetColor();
    }

    /// <summary>
    /// Writes the object to the console and ends the line.
    /// </summary>
    /// <param name="obj">The object to print.</param>
    /// <param name="foreground">The console color used for the text. The default is <see cref="ConsoleColor.Gray"/>.</param>
    public static void PrintLine(this object obj, ConsoleColor foreground = ConsoleColor.Gray)
    {
        Console.ForegroundColor = foreground;
        Console.WriteLine(obj);
        Console.ResetColor();
    }

    /// <summary>
    /// Writes the information text, a space, and the object to the console, then ends the line.
    /// </summary>
    /// <param name="obj">The object to print.</param>
    /// <param name="infoText">The text written before the object.</param>
    /// <param name="foreground">The console color used for the text. The default is <see cref="ConsoleColor.Gray"/>.</param>
    public static void PrintLine(this object obj, string infoText, ConsoleColor foreground = ConsoleColor.Gray)
    {
        Console.ForegroundColor = foreground;
        Console.WriteLine($"{infoText} {obj}");
        Console.ResetColor();
    }

    /// <summary>
    /// Writes the string to the console and ends the line.
    /// </summary>
    /// <param name="obj">The string to print.</param>
    /// <param name="foreground">The console color used for the text. The default is <see cref="ConsoleColor.Gray"/>.</param>
    public static void PrintLine(this string obj, ConsoleColor foreground = ConsoleColor.Gray)
    {
        Console.ForegroundColor = foreground;
        Console.WriteLine(obj);
        Console.ResetColor();
    }

    /// <summary>
    /// Writes the information text, a space, and the string to the console, then ends the line.
    /// </summary>
    /// <param name="obj">The string to print.</param>
    /// <param name="infoText">The text written before the string.</param>
    /// <param name="foreground">The console color used for the text. The default is <see cref="ConsoleColor.Gray"/>.</param>
    public static void PrintLine(this string obj, string infoText, ConsoleColor foreground = ConsoleColor.Gray)
    {
        Console.ForegroundColor = foreground;
        Console.WriteLine($"{infoText} {obj}");
        Console.ResetColor();
    }
}
