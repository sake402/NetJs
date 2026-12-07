using System.Buffers;

namespace System.Text.Unicode
{
    //    [NetJs.VerbatimReplacement(
    //        //Cast to void* while not neccessary here breaks our runtime as an arbitrary number returned by Unsafe.ByteOffset cannot be converted to a pointer
    //        "if ((nint)(void*)Unsafe.ByteOffset(ref *pInputBuffer, ref *pFinalPosWhereCanReadDWordFromInputBuffer) >= 4 * sizeof(uint))",
    //        "if (Unsafe.ByteOffset(ref *pInputBuffer, ref *pFinalPosWhereCanReadDWordFromInputBuffer) >= 4 * sizeof(uint))")]
    //    [NetJs.VerbatimReplacement(
    //        //Cast to void* while not neccessary here breaks our runtime as an arbitrary number returned by Unsafe.ByteOffset cannot be converted to a pointer
    //        "(nuint)(void*)Unsafe.ByteOffset(ref *pInputBuffer, ref *pFinalPosWhereCanReadDWordFromInputBuffer) + 4;",
    //        "(nuint)Unsafe.ByteOffset(ref *pInputBuffer, ref *pFinalPosWhereCanReadDWordFromInputBuffer) + 4;")]
    //    [NetJs.VerbatimReplacement(
    //        //Cast to void* while not neccessary here breaks our runtime as an arbitrary number returned by Unsafe.ByteOffset cannot be converted to a pointer
    //        "(uint)(void*)Unsafe.ByteOffset(ref *pInputBuffer, ref *pFinalPosWhereCanReadDWordFromInputBuffer) + 4;",
    //        "(uint)Unsafe.ByteOffset(ref *pInputBuffer, ref *pFinalPosWhereCanReadDWordFromInputBuffer) + 4;")]
    //    [NetJs.VerbatimReplacement(
    //        //Cast to void* while not neccessary here breaks our runtime as an arbitrary number returned by Unsafe.ByteOffset cannot be converted to a pointer
    //        "(int)(void*)Unsafe.ByteOffset(ref *pInputBuffer, ref *pFinalPosWhereCanReadDWordFromInputBuffer) + 4;",
    //        "(int)Unsafe.ByteOffset(ref *pInputBuffer, ref *pFinalPosWhereCanReadDWordFromInputBuffer) + 4;")]
    internal static unsafe partial class Utf8Utility
    {
        //[NetJs.MemberReplace(nameof(TranscodeToUtf8))]
        //public static OperationStatus TranscodeToUtf8Impl(char* pInputBuffer, int inputLength, byte* pOutputBuffer, int outputBytesRemaining, out char* pInputBufferRemaining, out byte* pOutputBufferRemaining)
        //{
        //    var input = NetJs.Script.Ref<char>(pInputBuffer);
        //    var output = NetJs.Script.Ref<byte>(pOutputBuffer);
        //}
    }
}