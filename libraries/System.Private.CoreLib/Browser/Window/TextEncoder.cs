namespace Window
{
    [NetJs.External]
    public class TextEncoder
    {
        public extern TextEncoder();
        public extern Uint8Array encode(string text);
    }
}