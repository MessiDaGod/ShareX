#region License Information (GPL v3)

/*
    ShareX - A program that allows you to take screenshots and share any file type
    Copyright (c) 2007-2026 ShareX Team

    This program is free software; you can redistribute it and/or
    modify it under the terms of the GNU General Public License
    as published by the Free Software Foundation; either version 2
    of the License, or (at your option) any later version.

    This program is distributed in the hope that it will be useful,
    but WITHOUT ANY WARRANTY; without even the implied warranty of
    MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the
    GNU General Public License for more details.

    You should have received a copy of the GNU General Public License
    along with this program; if not, write to the Free Software
    Foundation, Inc., 51 Franklin Street, Fifth Floor, Boston, MA  02110-1301, USA.

    Optionally you can also view the license at <http://www.gnu.org/licenses/>.
*/

#endregion License Information (GPL v3)

using ShareX.OCR;
using System.Runtime.InteropServices;
using Bitmap = SkiaSharp.SKBitmap;

namespace ShareX.Tools;

public static class OCRHelper
{
    public static Task<OCRResult> Recognize(Bitmap bitmap)
    {
        return Task.Run(() =>
        {
            try
            {
                return PaddleOCREngine.Shared.Recognize(bitmap);
            }
            catch (Exception e) when (OperatingSystem.IsMacOS() && IsLibraryMissing(e))
            {
                // ONNX Runtime is made for Apple silicon only, so on an Intel Mac there is nothing to load. What
                // would be shown otherwise is "The type initializer for ...NativeMethods threw an exception".
                throw new PlatformNotSupportedException(RuntimeInformation.ProcessArchitecture == Architecture.X64 ?
                    "Text recognition is not available on an Intel Mac. The library it runs on is made for Apple silicon only." :
                    "Text recognition is not available: its library could not be loaded on this Mac.", e);
            }
        });
    }

    private static bool IsLibraryMissing(Exception? e)
    {
        for (; e != null; e = e.InnerException)
        {
            if (e is DllNotFoundException)
            {
                return true;
            }
        }

        return false;
    }

    public static async Task<string> OCR(Bitmap bitmap, bool singleLine = false, bool separateParagraphs = true)
    {
        OCRResult result = await Recognize(bitmap);
        return result.GetText(singleLine, separateParagraphs);
    }
}
