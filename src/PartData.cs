using System;
using System.Buffers.Binary;
using System.IO;
using System.Numerics;

namespace BlackTemplars;

internal sealed record Surface(Vector4 Base,float Metal,float Rough,bool TwoSided,byte[]? Color,byte[]? Normal,byte[]? Occlusion,byte[]? Dye,byte[]? Packed)
{
    internal bool Textured=>Color!=null||Normal!=null||Occlusion!=null||Dye!=null||Packed!=null;
}
internal sealed record Geometry(Vector3[] Points,Vector3[]? Normals,Vector4[]? Tangents,Vector2[]? Texcoord,int[] Indices,Surface Material);
internal sealed record PartData(Placement Pose,Geometry[] Batches,int Triangles)
{
    // An ornament, badge or incorrectly scaled test export must never expose a missing head.
    internal bool SizedForReplacement(Joint joint)
    {
        if(Pose.Offset.Length()>(joint==Joint.Head?.22f:.6f))return false;
        Vector3 min=new(float.PositiveInfinity),max=new(float.NegativeInfinity);
        foreach(var g in Batches)
            foreach(var p in g.Points){min=Vector3.Min(min,p);max=Vector3.Max(max,p);}
        var span=max-min;
        return joint switch{
            Joint.Head=>span.X>=.15f&&span.Y>=.2f&&span.Z>=.15f&&span.Length()<=.70f,
            Joint.Sword=>span.Length() is >=.75f and <=2.7f,
            _=>false
        };
    }
}

internal static class ImageLimits
{
    internal static (int w,int h) Dimensions(byte[] image)
    {
        if(image.Length is <24 or >12582912)throw new InvalidDataException("Texture file size.");
        int U16(int offset)=>BinaryPrimitives.ReadUInt16BigEndian(image.AsSpan(offset,2));
        int I32(int offset)=>BinaryPrimitives.ReadInt32BigEndian(image.AsSpan(offset,4));
        static (int,int) Check(int w,int h){
            if(w is <1 or >2048||h is <1 or >2048)throw new InvalidDataException("Texture outside 1..2048.");
            return (w,h);
        }
        if(BinaryPrimitives.ReadUInt64BigEndian(image)==0x89504E470D0A1A0AUL && I32(8)==13 && I32(12)==0x49484452)
            return Check(I32(16),I32(20));
        if(U16(0)==0xffd8){
            for(int k=2;k+9<image.Length&&image[k]==255;){
                int type=image[k+1];
                if(type==255){k++;continue;}
                int length=U16(k+2);
                if(length<2||k+2+length>image.Length)break;
                if(type is 0xc0 or 0xc1 or 0xc2)return Check(U16(k+7),U16(k+5));
                k+=length+2;
            }
        }
        throw new InvalidDataException("Expected PNG or JPEG texture.");
    }
}
