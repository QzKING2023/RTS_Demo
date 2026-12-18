"""Uniform rigid grouser centres and tangent angles. Coordinates relative to each track pivot."""
from math import pi,sin,cos
R=.575
STRAIGHT=3.24
PERIMETER=2*STRAIGHT+2*pi*R
SHOES=38
PITCH=PERIMETER/SHOES
Z0=-.623
def point(index,offset=0):
    u=(index*PITCH+offset)%PERIMETER
    if u<=STRAIGHT:
        return u-STRAIGHT/2,Z0,0
    if u<=STRAIGHT+pi*R:
        a=(u-STRAIGHT)/R
        return STRAIGHT/2+R*sin(a),Z0+R*(1-cos(a)),a
    if u<=2*STRAIGHT+pi*R:
        return STRAIGHT/2-(u-STRAIGHT-pi*R),Z0+2*R,pi
    a=(u-2*STRAIGHT-pi*R)/R
    return -STRAIGHT/2-R*sin(a),Z0+R*(1+cos(a)),pi+a
