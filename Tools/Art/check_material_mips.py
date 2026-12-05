"""Check authored material IDs, CPU mip filtering and baked window surface registration."""
from argparse import ArgumentParser
from pathlib import Path

import numpy as np
from PIL import Image

from build_city_facades import (BRICK, CONCRETE, FACADES, GLASS, METAL, PADDING,
                                RECESS, TILE, TIMBER, facade_tile)
from build_track_props import ATLAS_PAD, ATLAS_TILE, PALETTE
from character_atlas import PAD, SLOTS


def bilinear(plane, x, y):
    """Sample in image pixels. Integers denote texel edges, not centres."""
    x, y = x - .5, y - .5
    ix, iy = np.floor(x).astype(int), np.floor(y).astype(int)
    fx, fy = x - ix, y - iy
    ix1 = np.clip(ix+1, 0, plane.shape[1]-1)
    iy1 = np.clip(iy+1, 0, plane.shape[0]-1)
    ix = np.clip(ix, 0, plane.shape[1]-1)
    iy = np.clip(iy, 0, plane.shape[0]-1)
    return ((1-fx)*(1-fy)*plane[iy, ix] + fx*(1-fy)*plane[iy, ix1] +
            (1-fx)*fy*plane[iy1, ix] + fx*fy*plane[iy1, ix1])


def compare_mips(image, cells, name):
    metal = np.asarray(Image.open(image), dtype=float)[...,0]
    for lod in range(6):
        step = 2**lod
        height, width = metal.shape
        mip = metal.reshape(height//step,step,width//step,step).mean(axis=(1,3))
        for slot, (x,y,w,h,pad) in cells.items():
            tile = mip[y//step:(y+h)//step,x//step:(x+w)//step]
            u = np.linspace(pad,w-pad,17) / step
            v = np.linspace(pad,h-pad,17) / step
            uu, vv = np.meshgrid(u,v)
            # Compare actual atlas filtering with isolation of the same tile.
            actual = bilinear(mip, uu+x/step, vv+y/step)
            standalone = bilinear(tile, uu, vv)
            assert np.max(np.abs(actual-standalone)) < 1e-7, (name, slot, lod)
    print(f'{name}: {len(cells)} slots x 6 mip levels x 289 UV samples, with zero '
          'metallic difference from independently clamped tiles (uncompressed CPU box mips).')


def inspect_facades(textures):
    maps = {role: np.asarray(Image.open(textures/f'city_facades{role}.png'))
            for role in ('', '_emission', '_normal', '_surface')}
    normal = maps['_normal'].astype(float)/127.5-1
    assert all(value.shape[:2] == (1024,1024) for value in maps.values())
    assert np.abs(np.linalg.norm(normal,axis=-1)-1).max() < .014
    assert not maps['_surface'][...,1:3].any()
    assert Image.open(textures/'city_facades_surface.png').mode == 'RGBA'
    pixels = {}
    for index, facade in enumerate(FACADES):
        _, _, material = facade_tile(np.random.default_rng(1027 + index*11), *facade, worn=bool(index % 2))
        ids = np.asarray(material)
        x, y = index%4*TILE + PADDING, index//4*TILE + PADDING
        finish = maps['_surface'][y:y+ids.shape[0],x:x+ids.shape[1]]
        for mat in (BRICK,CONCRETE,GLASS,METAL,RECESS,TIMBER):
            if (select := ids == mat).any():
                pixels.setdefault(mat, []).append(finish[select])
        active = maps['_emission'][y:y+ids.shape[0],x:x+ids.shape[1]].max(axis=-1) > 128
        assert active.any() and np.all(ids[active] == GLASS), 'Emissive interior escapes its glass pane'
    pixels = {mat: np.concatenate(chunks) for mat,chunks in pixels.items()}
    assert all(not pixels[mat][:,0].any() for mat in (GLASS,BRICK,CONCRETE,TIMBER,RECESS))
    assert np.all(pixels[METAL][:,0] == 156)
    assert np.min(pixels[GLASS][:,3]) > np.max(pixels[METAL][:,3])
    assert np.min(pixels[METAL][:,3]) > np.max(pixels[CONCRETE][:,3])
    print('FACADE FINISH: eight envelopes. Lit windows coincide with dielectric glass; '
          'mullions carry metal, timber and broken openings stay rough.')


if __name__ == '__main__':
    parser = ArgumentParser(description=__doc__)
    parser.add_argument('--resources', type=Path, default=Path(__file__).resolve().parents[2]/'Assets/Resources')
    resources = parser.parse_args().resources
    compare_mips(resources/'ProductionArt/CharacterAtlas_surface.png',
                 {slot: (*rect,PAD) for slot,rect in SLOTS.items()}, 'Character')
    compare_mips(resources/'ProductionArt/TrackPropAtlas_surface.png',
                 {i: (i%4*ATLAS_TILE,i//4*ATLAS_TILE,ATLAS_TILE,ATLAS_TILE,ATLAS_PAD)
                  for i in range(len(PALETTE))}, 'Track')
    compare_mips(resources/'ProductionArt/CombatAtlas_surface.png',
                 {i: (i%4*128,i//4*128,128,128,ATLAS_PAD) for i in range(10)}, 'Combat')
    compare_mips(resources/'Textures/city_facades_surface.png',
                 {i: (i%4*TILE,i//4*TILE,TILE,TILE,PADDING) for i in range(16)}, 'City')
    inspect_facades(resources/'Textures')
