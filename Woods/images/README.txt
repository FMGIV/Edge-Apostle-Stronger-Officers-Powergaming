FROST ASSETS
============

Put your images in this folder. Two optional files, both PNG with alpha:

1. snowflake.png   (PREFERRED)
   A single snowflake / ice crystal, transparent background, centred in the image.
   The mod randomly scales / rotates / scatters copies of it to build a frost layer.
   Tips:
     - background MUST be transparent (not white), otherwise you get white squares
     - render it reasonably large (e.g. 512x512) so it stays sharp when scaled down
     - a slightly soft / feathered edge looks more like real frost

2. frost.png       (FALLBACK)
   A ready-made full-screen frost overlay (transparent centre, frosty edges).
   Used only when snowflake.png is absent.

Priority: snowflake.png  ->  frost.png  ->  built-in procedural crystals.

Parameters live in the recipe json (see examples/frost_example.json):
    "frost": {"strength":0.8, "coverage":0.55, "count":180,
              "size":[0.05,0.22], "edgeBias":0.7, "softness":0.45, "creep":0.35}

The collage pattern is randomised once per game launch (not stored in saves).
