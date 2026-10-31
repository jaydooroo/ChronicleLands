namespace Chronicle.ArtGen;

/// <summary>A contact sheet of every sprite, tinted with sample nation colours and enlarged, for reviewing the art.</summary>
public static class Preview
{
    static readonly Rgba[] SampleColours = [Rgba.Hex("5fd08a"), Rgba.Hex("e86aa8"), Rgba.Hex("6a8ee8"), Rgba.Hex("e8a04a")];

    public static void Write(string path, Canvas peopleBody, Canvas peopleCloth, Canvas buildBody, Canvas buildCloth,
        Canvas houseBody, Canvas houseCloth, Canvas cartBody, Canvas cartCloth, Canvas icons, int pw, int ph, int bw, int bh, int frames, int races, int roles)
    {
        const int PeopleScale = 5, BuildScale = 3, IconScale = 3, Pad = 24, Gap = 6;
        int peopleW = frames * (pw * PeopleScale + Gap) + Pad;
        int peopleH = races * roles * (ph * PeopleScale + Gap) + races * Gap * 2;
        int buildingsW = Pad + 2 * (4 * (bw * BuildScale + 6) + Pad);
        int width = Math.Max(Math.Max(Pad * 2 + peopleW * 2, buildingsW), Pad * 4 + cartBody.Width * PeopleScale + icons.Width * IconScale + races * (houseBody.Width * BuildScale + Gap));
        int height = Pad + 2 * roles * (ph * PeopleScale + Gap) + Gap * 3 + Pad + 2 * (bh * BuildScale + 6) + Pad + Math.Max(icons.Height * IconScale, cartBody.Height * PeopleScale) + Pad;
        var sheet = new Canvas(width, height);
        sheet.Fill(Rgba.Hex("141c21"));

        // People in two columns of races: human & sylvan on the left, stonekin & tusk on the right.
        for (int r = 0; r < races; r++)
            for (int role = 0; role < roles; role++)
            {
                int block = r % 2, rowInBlock = (r / 2) * roles + role;
                int y = Pad + rowInBlock * (ph * PeopleScale + Gap) + (r / 2) * Gap * 3;
                for (int f = 0; f < frames; f++)
                {
                    int x = Pad + block * peopleW + f * (pw * PeopleScale + Gap);
                    var row = r * roles + role;
                    sheet.Blit(Crop(peopleCloth, f * pw, row * ph, pw, ph), x, y, PeopleScale, SampleColours[r]);
                    sheet.Blit(Crop(peopleBody, f * pw, row * ph, pw, ph), x, y, PeopleScale);
                }
            }

        int buildTop = Pad + 2 * roles * (ph * PeopleScale + Gap) + Gap * 3 + Pad;
        for (int r = 0; r < races; r++)
            for (int t = 0; t < 4; t++)
            {
                int x = Pad + r % 2 * (4 * (bw * BuildScale + 6) + Pad) + t * (bw * BuildScale + 6), y = buildTop + r / 2 * (bh * BuildScale + 6);
                sheet.Blit(Crop(buildCloth, t * bw, r * bh, bw, bh), x, y, BuildScale, SampleColours[r]);
                sheet.Blit(Crop(buildBody, t * bw, r * bh, bw, bh), x, y, BuildScale);
            }

        int bottom = buildTop + 2 * (bh * BuildScale + 6) + Pad;
        sheet.Blit(cartCloth, Pad, bottom, PeopleScale, SampleColours[0]);
        sheet.Blit(cartBody, Pad, bottom, PeopleScale);
        sheet.Blit(icons, Pad * 2 + cartBody.Width * PeopleScale, bottom + 4, IconScale);
        // Street houses: each race's variants side by side, in its sample colour.
        int hx = Pad * 3 + cartBody.Width * PeopleScale + icons.Width * IconScale, hh = houseBody.Height / races;
        for (int r = 0; r < races; r++)
        {
            int x = hx + r * (houseBody.Width * BuildScale + Gap);
            sheet.Blit(Crop(houseCloth, 0, r * hh, houseBody.Width, hh), x, bottom, BuildScale, SampleColours[r]);
            sheet.Blit(Crop(houseBody, 0, r * hh, houseBody.Width, hh), x, bottom, BuildScale);
        }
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
