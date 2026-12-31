Colour management data used by the Blender view transforms of the image pipeline
(src/pbrt/imagepipeline/blenderview.cs). The files are copies of the ones in Blender's
release/datafiles/colormanagement (luts/ and filmic/), which are the files its OpenColorIO
configuration (config.ocio, "See ocio-license.txt") names for Filmic, AgX and Khronos PBR Neutral.
Filmic is by Troy James Sobotka. AgX is by Troy Sobotka, further developed by Zijun Eary Zhou,
Mark Faderbauer and Sakari Kapanen (https://github.com/EaryChow/AgX).
The directory is found through the environment variable MAGI_COLORMANAGEMENT or by searching
upwards from the executable for data/colormanagement.
