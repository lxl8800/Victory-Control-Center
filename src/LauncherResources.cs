using System;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Markup;
using System.Windows.Media.Imaging;

// Read the icon already stored in the Windows executable resource section.
// This avoids embedding another copy of the multi-resolution ICO for WPF.
static class LauncherResources {
    static Style scrollBarStyle;
    internal static Style ScrollBarStyle{
        get{
            if(scrollBarStyle==null)
                using(var source=Assembly.GetExecutingAssembly().GetManifestResourceStream("ScrollBar.xaml"))
                    scrollBarStyle=(Style)XamlReader.Load(source);
            return scrollBarStyle;
        }
    }
    const int RT_ICON=3, RT_GROUP_ICON=14;
    delegate bool EnumNames(IntPtr module,IntPtr type,IntPtr name,IntPtr param);
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode)] static extern IntPtr GetModuleHandle(string name);
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)] static extern bool EnumResourceNames(IntPtr module,IntPtr type,EnumNames callback,IntPtr param);
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)] static extern IntPtr FindResource(IntPtr module,IntPtr name,IntPtr type);
    [DllImport("kernel32.dll",SetLastError=true)] static extern IntPtr LoadResource(IntPtr module,IntPtr resource);
    [DllImport("kernel32.dll",SetLastError=true)] static extern uint SizeofResource(IntPtr module,IntPtr resource);
    [DllImport("kernel32.dll")] static extern IntPtr LockResource(IntPtr resource);
    static byte[] ReadNative(IntPtr module,IntPtr name,int type){
        IntPtr res=FindResource(module,name,new IntPtr(type));
        if(res==IntPtr.Zero)throw new InvalidDataException("Missing native resource "+type);
        uint length=SizeofResource(module,res);
        IntPtr data=LockResource(LoadResource(module,res));
        if(length==0||length>16*1024*1024||data==IntPtr.Zero)throw new InvalidDataException("Invalid native resource");
        byte[] bytes=new byte[(int)length];Marshal.Copy(data,bytes,0,bytes.Length);return bytes;
    }
    internal static Window LoadWindow(){
        using(var source=Assembly.GetExecutingAssembly().GetManifestResourceStream("Launcher.xaml.gz")){
            if(source==null)throw new InvalidDataException("Missing compressed Launcher.xaml");
            using(var zip=new GZipStream(source,CompressionMode.Decompress))
                return (Window)XamlReader.Load(zip);
        }
    }
    internal static BitmapFrame LoadBanner(){
        using(var stream=Assembly.GetExecutingAssembly().GetManifestResourceStream("MiamiBanner.jpg")){
            if(stream==null)throw new InvalidDataException("Missing embedded MiamiBanner.jpg");
            var image=BitmapFrame.Create(stream,BitmapCreateOptions.PreservePixelFormat,BitmapCacheOption.OnLoad);
            if(image.CanFreeze)image.Freeze();return image;
        }
    }
    internal static BitmapFrame LoadIcon(){
        IntPtr module=GetModuleHandle(null);
        byte[] group=null;Exception error=null;
        EnumNames callback=delegate(IntPtr m,IntPtr t,IntPtr n,IntPtr p){
            try{group=ReadNative(m,n,RT_GROUP_ICON);}catch(Exception e){error=e;}return false;
        };
        EnumResourceNames(module,new IntPtr(RT_GROUP_ICON),callback,IntPtr.Zero);
        if(error!=null)throw error;
        if(group==null||group.Length<6||BitConverter.ToUInt16(group,2)!=1)throw new InvalidDataException("Missing icon group");
        int count=BitConverter.ToUInt16(group,4);
        if(count<1||group.Length<6+14*count)throw new InvalidDataException("Invalid icon group");
        int best=6,largest=0;
        for(int i=0;i<count;i++){
            int offset=6+14*i;int width=group[offset]==0?256:group[offset],height=group[offset+1]==0?256:group[offset+1];
            if(width*height>largest){largest=width*height;best=offset;}
        }
        byte[] pixels=ReadNative(module,new IntPtr(BitConverter.ToUInt16(group,best+12)),RT_ICON);
        // Restore one standard ICO directory entry; decode with WPF, exactly as before.
        using(var memory=new MemoryStream()){
            using(var w=new BinaryWriter(memory,System.Text.Encoding.UTF8,true)){
                w.Write((ushort)0);w.Write((ushort)1);w.Write((ushort)1);
                w.Write(group,best,8);w.Write(pixels.Length);w.Write(22);w.Write(pixels);w.Flush();
            }
            memory.Position=0;
            var frame=new IconBitmapDecoder(memory,BitmapCreateOptions.PreservePixelFormat,BitmapCacheOption.OnLoad).Frames[0];
            if(frame.CanFreeze)frame.Freeze();return frame;
        }
    }
}
