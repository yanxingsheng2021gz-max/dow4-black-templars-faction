using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;

public static class CardPixels
{
    public static double Verify(string cardPath,string facePath) {
        using var card=new Bitmap(cardPath);
        using var face=new Bitmap(facePath);
        if(card.Width!=496||card.Height!=824||face.Width!=512||face.Height!=512||
           card.PixelFormat!=PixelFormat.Format32bppArgb||face.PixelFormat!=PixelFormat.Format32bppArgb)
            throw new InvalidDataException("Not RGBA: "+cardPath);
        // Sample the exact native sprite footprint including its upper square;
        // compare to the approved square in linear pixel coordinates.
        double delta=0;
        int hi=0,lo=0;
        for(int y=0;y<206;y++)
        for(int x=0;x<124;x++){
            var a=card.GetPixel(4*x+2,4*y+2);
            if(a.A!=255)throw new InvalidDataException("Unexpected alpha");
            if(a.R+a.G+a.B>475)hi++;
            if(a.R+a.G+a.B<170)lo++;
            if(y>=124)continue;
            var b=face.GetPixel((int)((4*x+2.5)*512/496),(int)((4*y+2.5)*512/496));
            if(b.A!=255)throw new InvalidDataException("Unexpected square alpha");
            delta+=Math.Abs(a.R-b.R)+Math.Abs(a.G-b.G)+Math.Abs(a.B-b.B);
        }
        delta/=124*124*3;
        if(hi<25||lo<400||delta>6)throw new InvalidDataException("Empty, clipped or wrong subject: "+cardPath);
        return Math.Round(delta,3);
    }
}
