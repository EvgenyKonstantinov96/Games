"""Three additional beveled weapons using the existing hand socket and barrel axis."""
from math import sin, cos, tau
from build_rifle import Shell


def pipe(shell, sections, x=0, y=.04):
    piece = Shell()
    piece.cylinder(sections)
    first=len(shell.vertices)
    shell.vertices.extend((px+x,py+y-.04,pz) for px,py,pz in piece.vertices)
    shell.faces.extend([[first+i for i in face] for face in piece.faces])


def grip(shell):
    shell.housing([(-.08,.044,-.26,-.06),(-.035,.057,-.29,-.025),
                   (.034,.052,-.25,-.018),(.083,.035,-.13,-.025)])


pistol,steel=Shell(),Shell()
pistol.housing([(-.23,.047,-.045,.121),(-.19,.066,-.055,.139),
                (.42,.065,-.047,.133),(.49,.052,-.025,.106)])
grip(pistol)
steel.housing([(-.19,.064,.084,.128),(-.15,.068,.082,.145),(.40,.068,.079,.137),(.47,.053,.075,.116)])
pipe(steel,[(.43,.036),(.54,.038),(.56,.031),(.56,.022),(.53,.022)])
for z in (-.16,-.12,-.08):
    steel.housing([(z,.068,.025,.105),(z+.012,.072,.028,.102)])
pistol.housing([(-.21,.025,.131,.164),(-.17,.028,.13,.163)])
pistol.housing([(.37,.015,.133,.159),(.40,.015,.13,.156)])
# Separate the slide, ejection window, rear flutes and finger guard in silhouette.
steel.cheek(.031,.248,.029,.099,.059,.070,.014)
pistol.cheek(.049,.222,.045,.087,.069,.072,.009)
for z in (-.151,-.111,-.071,.290,.333,.376):
    pistol.cheek(z,z+.016,.061,.118,.064,.073,.004,.014)
steel.disc(-.105,-.002,.015,.072)
steel.disc(.024,-.014,.011,.071)
steel.housing([(-.050,.052,-.288,-.264),(-.032,.061,-.299,-.265),(.038,.055,-.26,-.244)])
pistol.housing([(.049,.022,-.147,-.129),(.174,.022,-.147,-.129),
                (.208,.024,-.121,-.089),(.215,.025,-.090,-.039),(.227,.024,-.076,-.032)])
steel.housing([(.108,.013,-.118,-.103),(.125,.013,-.108,-.052),(.145,.013,-.073,-.043)])
for y in (-.219,-.181,-.143):
    steel.cheek(-.037,.028,y,y+.010,.04,.055,.003,.002)
pistol.housing([(.242,.044,-.061,-.034),(.411,.041,-.056,-.035)])
pistol.save("lux_weapon_pistol");steel.save("lux_weapon_pistol_steel")

shotgun,steel=Shell(),Shell()
shotgun.housing([(-.72,.068,-.12,.12),(-.66,.083,-.14,.13),(-.49,.066,-.059,.131),
                  (-.28,.044,-.015,.126),(-.20,.052,-.02,.127)])
shotgun.housing([(-.22,.080,-.05,.151),(.24,.081,-.06,.154),(.29,.067,-.041,.132)])
grip(shotgun)
shotgun.housing([(.32,.083,-.049,.107),(.40,.096,-.064,.12),(.72,.088,-.057,.114),(.77,.066,-.033,.094)])
pipe(steel,[(.22,.045),(.95,.042),(1.48,.039),(1.52,.046),(1.55,.040),(1.55,.028),(1.51,.028)])
pipe(steel,[(.27,.036),(1.13,.034),(1.17,.029)],y=-.063)
for z in (.41,.47,.53,.59,.65):
    steel.housing([(z,.092,-.058,.113),(z+.016,.096,-.057,.115)])
# Shoulder pad, worn comb, ribbed pump and split vent rib.
steel.housing([(-.719,.071,-.119,.12),(-.684,.080,-.136,.129)])
shotgun.housing([(-.662,.040,.110,.135),(-.593,.054,.104,.158),(-.358,.045,.098,.137)])
steel.cheek(-.634,-.436,.003,.079,.050,.076,.02,.018)
shotgun.cheek(-.622,-.456,.020,.064,.075,.079,.012,.013)
steel.cheek(-.138,.161,.032,.124,.076,.087,.018)
shotgun.cheek(-.114,.132,.047,.108,.085,.090,.011)
for z in (-.165,.194):
    steel.disc(z,.012,.017,.092)
for z in (.399,.466,.533,.600,.667):
    shotgun.cheek(z,z+.032,-.026,.082,.081,.099,.01,-.015)
steel.housing([(.042,.023,-.159,-.134),(.183,.023,-.155,-.13),
               (.223,.025,-.114,-.037)])
shotgun.housing([(.103,.016,-.126,-.108),(.132,.017,-.103,-.042)])
for z in (.77,.94,1.11,1.28,1.44):
    shotgun.housing([(z,.013,.067,.113),(z+.026,.013,.067,.113)])
steel.housing([(.747,.015,.106,.12),(1.485,.014,.106,.12)])
pipe(shotgun,[(1.049,.041),(1.068,.046),(1.099,.044),(1.112,.037)],y=-.063)
shotgun.save("lux_weapon_shotgun");steel.save("lux_weapon_shotgun_steel")

minigun,steel=Shell(),Shell()
minigun.housing([(-.48,.107,-.12,.17),(-.41,.150,-.15,.21),(.15,.15,-.14,.21),(.28,.119,-.10,.17)])
grip(minigun)
# Open carry bridge. All fixed pieces must stay off the rotating steel layer.
minigun.housing([(-.27,.044,.185,.236),(-.233,.051,.186,.305),(-.182,.047,.187,.305)])
minigun.housing([(.12,.046,.183,.303),(.169,.051,.185,.31),(.21,.044,.177,.226)])
minigun.housing([(-.246,.045,.266,.305),(-.21,.055,.266,.32),(.157,.055,.266,.32),(.182,.045,.266,.304)])
minigun.cheek(-.355,.086,-.063,.128,.139,.166,.027)
for i in range(7):
    z=-.34+i*.057
    minigun.cheek(z,z+.027,-.045,.111,.16,.179,.008,.024)
for z in (-.4,.15):
    minigun.disc(z,.032,.038,.169)
minigun.housing([(-.475,.118,-.121,.17),(-.433,.154,-.148,.201)])
for z in (-.398,-.349,-.3):
    minigun.housing([(z,.154,-.105,.171),(z+.021,.16,-.106,.201)])
pipe(steel,[(.19,.17),(.25,.18),(.34,.17),(.36,.145)])
for i in range(6):
    angle=i*tau/6
    x,y=.116*cos(angle),.04+.116*sin(angle)
    pipe(steel,[(.31,.035),(1.12,.035),(1.20,.041),(1.27,.041),(1.29,.033),(1.29,.022),(1.26,.022)],x,y)
    # Rings travel with the six rotating barrels.
    pipe(steel,[(.39,.039),(.412,.043),(.453,.043),(.47,.036)],x,y)
pipe(steel,[(.626,.154),(.64,.165),(.671,.165),(.685,.155)])
pipe(minigun,[(.91,.172),(.97,.178),(1.02,.168)])
pipe(steel,[(1.16,.171),(1.20,.173),(1.23,.158)])
minigun.housing([(-.11,.19,-.145,-.075),(.18,.19,-.145,-.075)])
minigun.save("lux_weapon_minigun");steel.save("lux_weapon_minigun_steel")
