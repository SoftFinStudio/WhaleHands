// SPDX-License-Identifier: LicenseRef-MITNC-1.0
using UnityEngine;

namespace ArPet.Whale {
    public sealed partial class WhaleStudy {
        static readonly Color32 Terracotta = new(219,126,76,255), Peacock = new(71,151,159,255);

        void TravelButton(Rect r) {
            bool over=Hot(r);
            IconBed(r, false);
            float x=r.center.x-23, y=r.center.y-(over?24:22);
            if (OnTrain) CottageGlyph(x,y);
            else EngineGlyph(x,y);
            if (Hit(r,UIKey.Travel,false) && owner<0 && !Occupied) {
                CloseDrawers();
                ToggleTrain();
            }
        }

        void EngineGlyph(float x,float y) {
            // Tiny side-view steam engine with an enamel cab, brass dome,
            // two linked wheels and a single puff above the stack.
            void LineAt(float dx,float dy,float w,float h,float radius,Color fill) =>
                Paint(new Rect(x+dx,y+dy,w,h),fill,radius);
            LineAt(6,3,7,7,4,Ink); LineAt(7.4f,4.2f,4.2f,4.2f,2.1f,Milk);
            LineAt(10,10,9,14,2,Ink); LineAt(12,12,5,12,1,Terracotta);
            LineAt(8,10,13,5.5f,2.6f,Ink); LineAt(10,11.3f,9,2.4f,1.2f,Gold);
            LineAt(19,14,8,10,4,Ink); LineAt(20.7f,15.7f,4.6f,8,2.2f,Gold);
            LineAt(5,18,30,15,7,Ink); LineAt(6.7f,19.7f,26,11.6f,5.5f,Peacock);
            LineAt(10,20.6f,12,2,1,Mint);
            LineAt(5,21,5.5f,9,3,Ink); LineAt(6.2f,22.5f,3,5.5f,1.5f,Sand);
            LineAt(25,7,17,26,3,Ink); LineAt(26.7f,9,13.6f,23,2,Terracotta);
            LineAt(28,11,10.5f,11,2.5f,Ink); LineAt(29.4f,12.4f,7.7f,8,1.5f,Sky);
            LineAt(22,5,22,6.4f,3.2f,Ink); LineAt(24,6.5f,18,3.4f,1.7f,Gold);
            LineAt(2,28.7f,42,6,3,Ink); LineAt(3.8f,30,38.5f,3.2f,1.6f,Gold);
            for(int i=0;i<2;i++) {
                int dx=9+i*18;
                LineAt(dx,28,13,13,6.5f,Ink);
                LineAt(dx+1.8f,29.8f,9.4f,9.4f,4.7f,Blue);
                LineAt(dx+4,32,5,5,2.5f,Sand);
            }
        }

        void CottageGlyph(float x,float y) {
            Paint(new Rect(x+6,y+15,33,24),Ink,4);
            Paint(new Rect(x+7.8f,y+16,29.4f,21.3f),Sand,3);
            Paint(new Rect(x+12,y+21,10,17),Ink,2.5f);
            Paint(new Rect(x+13.5f,y+22.5f,7,14.5f),Peacock,1.5f);
            Paint(new Rect(x+17.5f,y+29,2,2),Milk,1);
            Paint(new Rect(x+25,y+22,9.5f,9.5f),Ink,2);
            Paint(new Rect(x+26.5f,y+23.5f,6.5f,6.5f),Sky,1);
            Paint(new Rect(x+30,y+6,7,12),Ink,2);
            Paint(new Rect(x+31.5f,y+7.5f,4,10),Terracotta,1);
            var old=GUI.matrix;
            try {
                // Draw both outlines before filling the ridge, so neither
                // edge leaves a dark seam across the other slope.
                for(int pass=0;pass<2;pass++) for(int i=0;i<2;i++) {
                    var roof=new Rect(x+.5f+i*18,y+9,26,9);
                    GUIUtility.RotateAroundPivot(i==0?-33:33,Px(roof).center);
                    if (pass==0) Paint(roof,Ink,4.5f);
                    else Paint(Shrink(roof,1.6f),Terracotta,3);
                    GUI.matrix=old;
                }
            } finally { GUI.matrix=old; }
            Paint(new Rect(x+4,y+36,37,4.5f),Ink,2);
        }

        void TicketGlyph(float x,float y) {
            // Perforation and foiled star echo the small tickets on the desk.
            var card=new Rect(x+3,y+4,66,42);
            Paint(card,Ink,8); Paint(Shrink(card,2),Milk,6);
            Paint(new Rect(x+6,y+7,14,36),Peacock,4.5f);
            Paint(new Rect(x+10,y+11,6,11),Mint,2);
            Paint(new Rect(x+10,y+25,6,3),Sand,1);
            Paint(new Rect(x+10,y+31,6,3),Sand,1);
            for(int i=0;i<5;i++) Paint(new Rect(x+23,y+8+i*7,1.7f,4),Terracotta,1);
            Paint(new Rect(x+30,y+9,32,32),Ink,16);
            Paint(new Rect(x+32,y+11,28,28),Sky,14);
            Stamp(12,x+34,y+13,24);
        }
    }
}
