namespace Chronicle.ArtGen;

/// <summary>A contact sheet of every sprite, tinted with sample nation colours and enlarged, for reviewing the art.</summary>
public static class Preview
{
    static readonly Rgba[] SampleColours = [Rgba.Hex("5fd08a"), Rgba.Hex("e86aa8"), Rgba.Hex("6a8ee8"), Rgba.Hex("e8a04a")];

    public static void Write(string path, Canvas peopleBody, Canvas peopleCloth, Canvas buildBody, Canvas buildCloth,
        Canvas cartBody, Canvas cartCloth, Canvas icons, int pw, int ph, int bw, int bh, int personCols, int races)
    {
        const int PeopleScale = 6, BuildScale = 5, IconScale = 3, Pad = 24;
        int peopleW = personCols * (pw * PeopleScale + 8);
        int buildW = 4 * (bw * BuildScale + 10);
        int width = Math.Max(Pad * 3 + peopleW + buildW, Pad * 3 + cartBody.Width * PeopleScale + icons.Width * IconScale);
        int height = Pad * 2 + races * (Math.Max(ph * PeopleScale, bh * BuildScale) + 14) + icons.Height * IconScale + cartBody.Height * PeopleScale + Pad * 2;
        var sheet = new Canvas(width, height);
        sheet.Fill(Rgba.Hex("141c21"));

        for (int r = 0; r < races; r++)
        {
            int rowY = Pad + r * (Math.Max(ph * PeopleScale, bh * BuildScale) + 14);
            var tint = SampleColours[r % SampleColours.Length];
            for (int c = 0; c < personCols; c++)
            {
                var body = Crop(peopleBody, c * pw, r * ph, pw, ph);
                var cloth = Crop(peopleCloth, c * pw, r * ph, pw, ph);
                int x = Pad + c * (pw * PeopleScale + 8), y = rowY;
                sheet.Blit(cloth, x, y, PeopleScale, tint);
                sheet.Blit(body, x, y, PeopleScale);
            }
            for (int t = 0; t < 4; t++)
            {
                var body = Crop(buildBody, t * bw, r * bh, bw, bh);
                var cloth = Crop(buildCloth, t * bw, r * bh, bw, bh);
                int x = Pad * 2 + peopleW + t * (bw * BuildScale + 10), y = rowY;
                sheet.Blit(cloth, x, y, BuildScale, tint);
                sheet.Blit(body, x, y, BuildScale);
            }
        }

        int bottom = Pad + races * (Math.Max(ph * PeopleScale, bh * BuildScale) + 14) + Pad / 2;
        sheet.Blit(cartCloth, Pad, bottom, PeopleScale, SampleColours[0]);
        sheet.Blit(cartBody, Pad, bottom, PeopleScale);
        sheet.Blit(icons, Pad * 2 + cartBody.Width * PeopleScale, bottom + 4, IconScale);
        sheet.Save(path);
    }

    static Canvas Crop(Canvas src, int x0, int y0, int w, int h)
    {
        var c = new Canvas(w, h);
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++) c.Set(x, y, src.Get(x0 + x, y0 + y));
        return c;
    }
}
