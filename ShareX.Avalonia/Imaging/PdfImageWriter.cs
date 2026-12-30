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

using SkiaSharp;

namespace ShareX.AvaloniaUI.Imaging
{
    /// <summary>
    /// Saves a picture as a PDF of one page, the page being the size of the picture. The pixels are kept as they are,
    /// without JPEG compression.
    /// </summary>
    public static class PdfImageWriter
    {
        // A PDF measures in points, 72 to the inch, and a picture's pixels are taken as 96 to the inch
        private const float PointsPerPixel = 72f / 96f;

        // The longest side a page may have in PDF readers. A longer picture gets a smaller page and keeps its pixels
        private const float MaximumPageSide = 14400f;

        public static bool IsPdfFile(string? filePath)
        {
            return string.Equals(Path.GetExtension(filePath), ".pdf", StringComparison.OrdinalIgnoreCase);
        }

        public static void Save(SKBitmap bitmap, string filePath)
        {
            ArgumentNullException.ThrowIfNull(bitmap);

            // Made in memory first, so a picture that cannot be written leaves an existing file as it was
            using MemoryStream pdf = new MemoryStream();
            Write(bitmap, pdf);
            pdf.Position = 0;

            using FileStream file = File.Create(filePath);
            pdf.CopyTo(file);
        }

        private static void Write(SKBitmap bitmap, Stream stream)
        {
            float scale = Math.Min(PointsPerPixel, MaximumPageSide / Math.Max(bitmap.Width, bitmap.Height));
            float width = bitmap.Width * scale;
            float height = bitmap.Height * scale;

            using SKDocument document = SKDocument.CreatePdf(stream, new SKDocumentPdfMetadata
            {
                Creator = "ShareX",
                Creation = DateTime.Now,
                Modified = DateTime.Now,
                RasterDpi = SKDocument.DefaultRasterDpi,
                EncodingQuality = 101 // Above 100 means lossless
            }) ?? throw new InvalidOperationException("The PDF could not be created.");

            using SKImage image = SKImage.FromBitmap(bitmap) ??
                throw new InvalidOperationException("The picture could not be read to save it as a PDF.");

            SKCanvas canvas = document.BeginPage(width, height);
            canvas.DrawImage(image, SKRect.Create(width, height));
            document.EndPage();
            document.Close();
        }
    }
}