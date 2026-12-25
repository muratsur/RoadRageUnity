using UnityEngine;

namespace RoadRage.UnityRemake
{
    internal static partial class StreetMap
    {
        internal readonly struct Junction
        {
            internal readonly int Number;
            internal readonly float Main, Along, Across;
            // Legal direction: 1 away from the main road / up the row, -1 back, anything else two-way.
            internal readonly int CrossFlow, AlongFlow;
            internal Junction(int number,float main,float along,float across,int crossFlow,int alongFlow)
            { Number=number; Main=main; Along=along; Across=across; CrossFlow=crossFlow; AlongFlow=alongFlow; }
        }

        internal static bool District(float d) => d>=960 && d<1696 || d>=20896 && d<21696;
        internal static Vector3 Outer(Junction[] row,int i,float lap=0)
        {
            var j=row[i];
            if (row==Madison || row==Lexington)
                return RoadPath.Point(lap+j.Along,j.Across,.19f);
            // Use a common tangent for each grid. Projecting each corner off a
            // different highway normal can fold adjacent blocks over one another.
            float anchor=row==First ? 1290 : 21330;
            var p=RoadPath.Point(anchor,j.Across)+RoadPath.Forward(anchor)*(j.Along-anchor);
            p.y=RoadPath.Center(j.Main).y+.15f;
            return p;
        }
        internal static Vector3 Inner(Junction[] row,int i,float lap=0) =>
            RoadPath.Point(lap+row[i].Main,row==First ? 23 : 0,row==First ? .15f : .05f);
    }
}
