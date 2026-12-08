"""Builds a ~30 s lifestyle video (Atlas Tissues style) from Beirut Lights' own photos and packshots."""
import os, subprocess, sys

# Usage: python tools/make-lifestyle-video.py <output.mp4> [work-folder]   (needs ffmpeg on PATH)
IMG = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "src", "BeirutLights.Web", "wwwroot", "images")
FINAL = sys.argv[1]
OUT_DIR = sys.argv[2] if len(sys.argv) > 2 else os.path.join(os.path.dirname(os.path.abspath(FINAL)), "lifestyle-shots")
os.makedirs(OUT_DIR, exist_ok=True)
W, H, FPS = 1280, 720, 25
DUR, FADE = 3.6, 0.7          # seconds per shot, cross-fade length
ENC = ["-c:v", "libx264", "-preset", "slow", "-crf", "20", "-pix_fmt", "yuv420p", "-r", str(FPS), "-an"]

def env(name): return os.path.join(IMG, "env", f"hanging-{name}-1080.webp")
def pack(name): return os.path.join(IMG, "scene", name)

def run(args):
    r = subprocess.run(["ffmpeg", "-v", "error", "-y", *args], capture_output=True, text=True)
    if r.returncode: sys.exit(r.stderr)

def lifestyle(out, photo, w, h, x0, y0, x1, y1):
    """A slow camera move across a 4:5 photo: a fixed 16:9 window panning from (x0,y0) to (x1,y1)."""
    x = f"{x0}+({x1}-{x0})*t/{DUR}"
    y = f"{y0}+({y1}-{y0})*t/{DUR}"
    vf = (f"crop={w}:{h}:'{x}':'{y}',scale={W}:{H}:flags=lanczos,"
          f"eq=saturation=1.06:contrast=1.03,format=yuv420p")
    run(["-loop", "1", "-framerate", str(FPS), "-t", str(DUR), "-i", photo, "-vf", vf, *ENC, out])

def packshot(out, background, product, height):
    """Product on a blurred room background, soft shadow, slow push-in."""
    grow = f"(1+0.06*t/{DUR})"
    fc = (
        f"[0:v]scale={W}:-2,crop={W}:{H},gblur=sigma=22,eq=brightness=0.02:saturation=1.08,vignette=PI/5[bg];"
        f"[1:v]format=rgba,split[p][s];"
        f"[s]colorchannelmixer=rr=0:gg=0:bb=0:aa=0.42,scale=-2:{height},gblur=sigma=14,"
        f"scale=w='iw*{grow}':h='ih*{grow}':eval=frame[shadow];"
        f"[p]scale=-2:{height}:flags=lanczos,scale=w='iw*{grow}':h='ih*{grow}':eval=frame[prod];"
        f"[bg][shadow]overlay=x='(W-w)/2+14':y='(H-h)/2+46':eval=frame[b1];"
        f"[b1][prod]overlay=x='(W-w)/2':y='(H-h)/2+20':eval=frame,format=yuv420p[v]"
    )
    run(["-loop", "1", "-framerate", str(FPS), "-t", str(DUR), "-i", background,
         "-loop", "1", "-framerate", str(FPS), "-t", str(DUR), "-i", product,
         "-filter_complex", fc, "-map", "[v]", *ENC, out])

def end_card(out):
    """Warm ivory card with a soft glow and the logo easing in."""
    logo = os.path.join(IMG, "brand", "logo-navy-640.webp")
    fc = (
        f"color=c=0xFBF7F0:s={W}x{H}:d={DUR}:r={FPS},format=rgb24,"
        f"geq=r='251-18*hypot(X-{W/2},Y-{H/2})/{W/2}':g='247-22*hypot(X-{W/2},Y-{H/2})/{W/2}':b='240-30*hypot(X-{W/2},Y-{H/2})/{W/2}'[bg];"
        f"[0:v]format=rgba,scale=560:-2:flags=lanczos,fade=t=in:st=0.3:d=0.9:alpha=1[logo];"
        f"[bg][logo]overlay=x='(W-w)/2':y='(H-h)/2',format=yuv420p[v]"
    )
    run(["-loop", "1", "-framerate", str(FPS), "-t", str(DUR), "-i", logo, "-filter_complex", fc, "-map", "[v]", *ENC, out])

shots = []
def shot(name): p = os.path.join(OUT_DIR, f"{len(shots):02d}-{name}.mp4"); shots.append(p); return p

# 1  Hand pulling a tissue (camera tilts down from the pack to the hand)
lifestyle(shot("in-use"), env("in-use"), 1080, 607, 0, 160, 0, 560)
# 2  العراقة on a warm office background
packshot(shot("araqa"), env("office"), pack("araqa-180-open-1400.webp"), 470)
# 3  Kitchen: the hanging pack by the counter
lifestyle(shot("kitchen"), env("kitchen"), 720, 405, 300, 430, 360, 390)
# 4  بيروت on the kitchen background
packshot(shot("beirut"), env("kitchen"), pack("beirut-500-open-1400.webp"), 520)
# 5  Bathroom
lifestyle(shot("bathroom"), env("bathroom"), 720, 405, 320, 450, 360, 405)
# 6  مونتروزا on the bathroom background
packshot(shot("montrosa"), env("bathroom"), pack("montrosa-500-open-1400.webp"), 500)
# 7  Office
lifestyle(shot("office"), env("office"), 720, 405, 330, 480, 380, 440)
# 8  ماستر on the hand-pulling background
packshot(shot("master"), env("in-use"), pack("master-340-open-1400.webp"), 500)
# 9  فريز on the office background
packshot(shot("freez"), env("office"), pack("freez-500-open-1400.webp"), 480)
# 10 Logo
end_card(shot("logo"))

# Join with cross-fades
inputs = sum((["-i", s] for s in shots), [])
chain, prev, offset = [], "[0:v]", 0.0
for i in range(1, len(shots)):
    offset += DUR - FADE
    label = f"[x{i}]" if i < len(shots) - 1 else "[out]"
    chain.append(f"{prev}[{i}:v]xfade=transition=fade:duration={FADE}:offset={offset:.3f}{label}")
    prev = label
run([*inputs, "-filter_complex", ";".join(chain), "-map", "[out]", *ENC, "-movflags", "+faststart", FINAL])
print("done", FINAL)
