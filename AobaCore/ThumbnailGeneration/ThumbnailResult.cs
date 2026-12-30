
using System;
using System.Collections.Generic;
using System.Text;

namespace AobaCore.ThumbnailGeneration;

public record struct ThumbnailResult(Stream Data, Size Dimensions);

public record Size(int Width, int Height);