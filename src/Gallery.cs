using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Windows.Forms;

namespace SummoningKey
{
    internal sealed class Gallery : Control
    {
        readonly float scale;
        readonly Font title,caption;
        readonly bool expanded;
        Entry map;
        Image[] pictures;
        internal int Index {get;private set;}
        internal int Count {get{return pictures==null?0:pictures.Length;}}
        int S(int n){return (int)Math.Round(n*scale);}
        Rectangle Action {get{return new Rectangle(Width-S(54),S(16),S(38),S(36));}}
        Rectangle Pager {get{return new Rectangle(Width-S(148),Height-S(57),S(130),S(38));}}

        internal static Image Preview(byte[] bytes)
        {
            try
            {
                using(var stream=new MemoryStream(bytes))
                using(var photo=Image.FromStream(stream,false,true))
                {
                    if((long)photo.Width*photo.Height>16000000) throw new InvalidDataException("Oversized preview.");
                    double fit=Math.Min(1,Math.Min(968.0/photo.Width,520.0/photo.Height));
                    return new Bitmap(photo,Math.Max(1,(int)(photo.Width*fit)),Math.Max(1,(int)(photo.Height*fit)));
                }
            }
            catch(Exception ex)
            {
                if(!(ex is ArgumentException || ex is OutOfMemoryException)) throw;
                throw new InvalidDataException("Invalid preview image.",ex);
            }
        }

        internal static Image[] LoadPictures(string directory,string key)
        {
            var list=new List<Image>();
            for(int i=0;i<6;i++)
            {
                string path=Path.Combine(directory,key+"-"+i+".jpg");
                if(!File.Exists(path)) continue;
                try
                {
                    using(var input=File.OpenRead(path))
                    using(var image=Image.FromStream(input,true,true))
                        list.Add(new Bitmap(image));
                }
                catch(Exception ex)
                {
                    if(!(ex is IOException || ex is UnauthorizedAccessException || ex is ArgumentException ||
                         ex is OutOfMemoryException)) throw;
                    foreach(var photo in list) photo.Dispose();
                    throw new InvalidDataException("Cannot read "+Path.GetFileName(path)+". Using the built-in cover.",ex);
                }
            }
            return list.ToArray();
        }

        internal Gallery(float scale,Font title,Font caption,bool expanded=false)
        {
            this.scale=scale;this.title=title;this.caption=caption;this.expanded=expanded;
            DoubleBuffered=true;
            SetStyle(ControlStyles.ResizeRedraw|ControlStyles.Selectable,true);
            TabStop=true;
            Cursor=Cursors.Hand;
            BackColor=Theme.Background;
        }

        internal void ShowMap(Entry selected,Image[] images,int index=0)
        {
            if(map==selected && images==pictures && map!=null){UpdateCaption();return;}
            map=selected;
            pictures=images;
            Visible=map!=null;
            if(map==null) {Index=0;return;}
            Index=index;
            UpdateCaption();
        }

        void UpdateCaption()
        {
            AccessibleName=map.Title+" image "+(Index+1)+" of "+Count+"  /  "+map.SourceLabel;
            AccessibleDescription="Left and right arrows change images. Enter opens the gallery. Escape closes it.";
            Invalidate();
        }

        internal void Step(int delta)
        {
            if(Count<2) return;
            Index=(Index+delta+Count)%Count;
            UpdateCaption();
        }

        void Toggle()
        {
            if(expanded) {FindForm().Close();return;}
            var area=Screen.FromControl(this).WorkingArea;
            using(var window=new Form {Text=Application.ProductName+"  /  "+map.Title,Icon=FindForm().Icon,StartPosition=FormStartPosition.CenterParent,
                MinimizeBox=false,ShowInTaskbar=false,BackColor=Theme.Background,KeyPreview=true})
            using(var view=new Gallery(scale,title,caption,true) {Dock=DockStyle.Fill})
            {
                window.ClientSize=new Size(Math.Min(S(1280),area.Width-S(48)),Math.Min(S(796),area.Height-S(90)));
                window.MinimumSize=new Size(S(490),S(340));
                window.Controls.Add(view);
                view.ShowMap(map,pictures,Index);
                window.KeyDown+=delegate(object sender,KeyEventArgs e){
                    if(e.KeyCode==Keys.Escape){e.SuppressKeyPress=true;window.Close();}
                };
                window.ShowDialog(FindForm());
                Index=view.Index;
                UpdateCaption();
            }
        }

        protected override bool IsInputKey(Keys key)
        {
            return key==Keys.Left || key==Keys.Right || key==Keys.Enter || base.IsInputKey(key);
        }
        protected override void OnKeyDown(KeyEventArgs e)
        {
            if(e.KeyCode==Keys.Left) Step(-1);
            else if(e.KeyCode==Keys.Right) Step(1);
            else if(e.KeyCode==Keys.Enter || e.KeyCode==Keys.Space) Toggle();
            else {base.OnKeyDown(e);return;}
            e.SuppressKeyPress=true;
        }
        protected override void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e);
            if(e.Button!=MouseButtons.Left || map==null) return;
            if(Count>1 && Pager.Contains(e.Location))
                Step(e.X<Pager.Left+Pager.Width/2?-1:1);
            else if(!expanded || Action.Contains(e.Location) || Count==1) Toggle();
            else Step(e.X<Width/2?-1:1);
        }
        protected override void OnGotFocus(EventArgs e){base.OnGotFocus(e);Invalidate();}
        protected override void OnLostFocus(EventArgs e){base.OnLostFocus(e);Invalidate();}
        protected override void OnPaint(PaintEventArgs e){Draw(e.Graphics);}

        internal void Draw(Graphics g)
        {
            g.Clear(Theme.Background);
            if(map==null || Width<1 || Height<1) return;
            g.InterpolationMode=InterpolationMode.HighQualityBicubic;
            Image image=pictures[Index];
            var glass=Color.FromArgb(212,12,15,18);
            if(expanded)
            {
                int space=Height-S(74);
                float fit=Math.Min((float)Width/image.Width,(float)space/image.Height);
                int w=(int)(image.Width*fit),h=(int)(image.Height*fit);
                g.DrawImage(image,new Rectangle((Width-w)/2,(space-h)/2,w,h));
            }
            else
            {
                Theme.Cover(g,image,ClientRectangle);
                var fade=new Rectangle(0,Height/2,Width,Height-Height/2);
                using(var wash=new LinearGradientBrush(new Point(0,fade.Top-1),new Point(0,Height+1),
                    Color.FromArgb(0,8,10,13),Color.FromArgb(228,8,10,13)))
                    g.FillRectangle(wash,fade);
                string label=map.Badge;
                int size=Math.Min(Width-S(92),TextRenderer.MeasureText(label,caption).Width+S(17));
                Theme.Fill(g,glass,new Rectangle(S(19),S(19),size,S(26)));
                Theme.Write(g,label,caption,Theme.Accent,new Rectangle(S(29),S(19),size-S(12),S(26)));
            }
            Theme.Write(g,map.Title,title,Theme.Light,new Rectangle(S(21),Height-S(69),Width-S(Count>1?180:42),S(57)));
            Theme.Fill(g,glass,Action);
            g.SmoothingMode=SmoothingMode.AntiAlias;
            using(var pen=new Pen(Theme.Light,1.8f*scale))
            {
                int x=Action.Left+Action.Width/2,y=Action.Top+Action.Height/2;
                if(expanded)
                {
                    g.DrawLine(pen,x-S(6),y-S(6),x+S(6),y+S(6));
                    g.DrawLine(pen,x-S(6),y+S(6),x+S(6),y-S(6));
                }
                else foreach(int dx in new[]{-1,1}) foreach(int dy in new[]{-1,1})
                {
                    g.DrawLine(pen,x+dx*S(8),y+dy*S(7),x+dx*S(3),y+dy*S(7));
                    g.DrawLine(pen,x+dx*S(8),y+dy*S(7),x+dx*S(8),y+dy*S(2));
                }
                if(Count>1)
                {
                    Theme.Fill(g,glass,Pager);
                    int cx=Pager.Left+Pager.Width/2,cy=Pager.Top+Pager.Height/2;
                    foreach(int sign in new[]{-1,1})
                    {
                        int tip=cx+sign*S(49);
                        g.DrawLines(pen,new[]{new Point(tip-sign*S(5),cy-S(5)),new Point(tip,cy),new Point(tip-sign*S(5),cy+S(5))});
                    }
                    TextRenderer.DrawText(g,(Index+1)+"  /  "+Count,caption,Pager,Theme.Light,
                        TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine);
                    if(!expanded)
                    {
                        int x1=Width*Index/Count,x2=Width*(Index+1)/Count;
                        Theme.Fill(g,Theme.Accent,new Rectangle(x1,Height-S(3),x2-x1,S(3)));
                    }
                }
            }
            if(Focused && ShowFocusCues) ControlPaint.DrawFocusRectangle(g,ClientRectangle,Theme.Light,Theme.Background);
        }
    }
}
