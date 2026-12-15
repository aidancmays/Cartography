# Changelog

## 0.4.0

- `Map.RevealAround` takes a `RevealLimit`. The new default, `Walls`, reveals everything reached over open floor within
  the radius and stops at walls that block sight. `JoinedRegions` is how it worked before (straight edges where a near
  region wasn't joined); `None` reveals the whole circle.
- `MapBuilder.AddWall`: `blocksSight` and `drawn`.
- `Cartography.Masonry`: walls and fences of generated borders are on the map too, and `MasonryMap.Build` takes the
  styles people see past (`seeThrough`). Needs Masonry 0.11.0.

## 0.3.0

- Drawing on the map: `MapStroke` (a line in world metres on one layer), `MapDrawing` (everyone's strokes, finding the
  ones a brush touches, a point budget per owner, packing for the network) and `MapInk` (draws them over a `MapView`).

## 0.2.0

- `MapView.LocalToWorld` and `MapView.ShownCentre`, for panning and zooming about the cursor.

## 0.1.0

- `MapBuilder`: regions (box footprints turned about Y) on layers, connections, walls and features, laid out on a
  grid per layer.
- `Map`: which region and layer a point is on, reveal around a point (limited to the region and its neighbours),
  reveal a region or everything, pack / unpack what has been seen (`SaveReveal` / `LoadReveal`).
- `MapView`: draws a layer as an inked map (paper, wash, outlines, walls, hatching, ragged reveal edge), centred on a
  world point at a chosen scale; `WorldToLocal` for placing marks.
- `MapMark`: inked dot, arrow, cross, ring, steps and square marks.
- `Cartography.Masonry` (only compiled with Masonry 0.4.0+): `MasonryMap.Build(LayoutBuilder)`.
