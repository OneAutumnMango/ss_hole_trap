using System;
using SlipSkidHoleTrap;

// Cut the square [0.25,0.5]x[0.25,0.5] (4 planes) out of the triangle (0,0) (2,0) (0,2): area 2 - 0.0625 is left.
(float x, float y)[] tri = { (0, 0), (2, 0), (0, 2) };
(float nx, float ny, float d)[] planes = { (1, 0, .5f), (-1, 0, -.25f), (0, 1, .5f), (0, -1, -.25f) };
var dist = new float[planes.Length * 3];

float Area()
{
    for (int p = 0; p < planes.Length; p++)
        for (int i = 0; i < 3; i++)
            dist[p * 3 + i] = planes[p].nx * tri[i].x + planes[p].ny * tri[i].y - planes[p].d;
    var polys = Clipper.Subtract(dist, planes.Length);
    if (polys == null) return -1;
    float sum = 0;
    foreach (var poly in polys)
        for (int i = 0; i < poly.Count; i++)
        {
            var a = At(poly[i]);
            var b = At(poly[(i + 1) % poly.Count]);
            sum += (a.x * b.y - b.x * a.y) / 2; // signed: a flipped winding fails the check
        }
    return sum;
}

(float x, float y) At(Clipper.Bary w) =>
    (w.A * tri[0].x + w.B * tri[1].x + w.C * tri[2].x, w.A * tri[0].y + w.B * tri[1].y + w.C * tri[2].y);

void Check(string name, float want)
{
    float got = Area();
    if (Math.Abs(got - want) > 1e-4f) throw new Exception($"{name}: {got}, want {want}");
    Console.WriteLine($"ok {name}");
}

Check("hole inside triangle", 2 - .0625f);
tri = new[] { (.3f, .3f), (.4f, .3f), (.3f, .4f) };
Check("triangle inside hole", 0);
tri = new[] { (3f, 3f), (4f, 3f), (3f, 4f) };
Check("triangle far away is untouched", -1);
// Every plane has a corner inside, yet the triangle misses the square.
tri = new[] { (0f, 0f), (.6f, 0f), (0f, .35f) };
Check("near miss is untouched", -1);
