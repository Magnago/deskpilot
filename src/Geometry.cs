namespace DeskPilot;
internal static class Geometry {
    internal static Rectangle? Zone(Frame frame,int[]? box){
        if(box is not [int l,int t,int r,int b]||l<0||t<0||r>frame.ImageSize.Width||b>frame.ImageSize.Height||r-l<5||b-t<5)return null;
        int X(int x)=>frame.Bounds.X+x*frame.Bounds.Width/frame.ImageSize.Width;
        int Y(int y)=>frame.Bounds.Y+y*frame.Bounds.Height/frame.ImageSize.Height;
        return Rectangle.FromLTRB(X(l),Y(t),X(r),Y(b));
    }
    internal static Color? Tint(string? color)=>color?.ToLowerInvariant() switch{
        "green"=>Color.FromArgb(25,117,77),"blue"=>Color.FromArgb(30,89,181),"pink"=>Color.FromArgb(161,48,108),
        "red"=>Color.FromArgb(162,48,52),"yellow"=>Color.FromArgb(132,98,6),"orange"=>Color.FromArgb(166,73,20),
        "purple"=>Color.FromArgb(100,60,171),_=>null};
}
