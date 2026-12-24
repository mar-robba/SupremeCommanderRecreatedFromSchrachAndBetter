namespace Rts.Platform;

/// <summary>
/// A colour on the screen (sRGB, straight alpha): four bytes R, G, B, A, the layout of a vertex colour and of a picture's pixel.
/// The numbers outside 0..255 are an error, not a clamp: a colour computed wrong must show at once.
/// </summary>
public record struct Colour
{
    public byte R, G, B, A;

    public Colour(byte r, byte g, byte b, byte a = 255)
    {
        R = r;
        G = g;
        B = b;
        A = a;
    }

    public Colour(int r, int g, int b, int a = 255) : this(checked((byte)r), checked((byte)g), checked((byte)b), checked((byte)a)) { }

    public static Colour White => new((byte)255, (byte)255, (byte)255);
    public static Colour Black => new((byte)0, (byte)0, (byte)0);
    /// <summary>Nothing: black with no alpha.</summary>
    public static Colour Blank => default;
    public static Colour LightGray => new((byte)200, (byte)200, (byte)200);
    public static Colour Gray => new((byte)130, (byte)130, (byte)130);
    public static Colour Red => new((byte)230, (byte)41, (byte)55);
    public static Colour Green => new((byte)0, (byte)228, (byte)48);
    public static Colour SkyBlue => new((byte)102, (byte)191, (byte)255);
    public static Colour Gold => new((byte)255, (byte)203, (byte)0);
}
