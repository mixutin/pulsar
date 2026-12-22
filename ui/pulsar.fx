// The pulsar behind the app: a dead star that turns and sweeps two beams past us, inside the cloud it left behind.
// Compiled into pulsar.ps by build.ps1 when the Windows SDK is there: fxc /T ps_3_0 /E main
sampler2D grain : register(s0); // smooth noise that repeats, one value per pixel
float2 size : register(c0); float3 place : register(c1); float time : register(c2); float dim : register(c3); float flash : register(c4); float2 look : register(c5);
float noise(float2 p) { return tex2Dlod(grain, float4(frac(p / 64), 0, 0)).r; }
float cloud(float2 p) { return noise(p) * .55 + noise(p * 2.03 + 7) * .27 + noise(p * 4.1 + 3) * .13 + noise(p * 8.3 + 1) * .05; }
float2 turn(float2 p, float a) { float s, c; sincos(a, s, c); return float2(c * p.x + s * p.y, c * p.y - s * p.x); }
float hash(float2 p) { p = frac(p * float2(.1031, .11369)); p += dot(p, p.yx + 19.19); return frac((p.x + p.y) * p.x * 7.13); }
float3 stars(float2 p, float k, float rare) {
  float2 g = p * k, id = floor(g); float h = hash(id); float2 at = float2(hash(id + 17), hash(id + 41)) * .7 + .15;
  return step(rare, h) * smoothstep(.11, 0, length(frac(g) - at)) * (.6 + .4 * sin(time * (.6 + h * 2) + h * 90)) * lerp(float3(.6, .85, 1), float3(1, .86, .72), hash(id + 5));
}
float4 main(float2 uv : TEXCOORD) : COLOR {
  float2 px = float2(uv.x - place.x, place.y - uv.y) * size / size.y, p = px / place.z + look * .25; float r = length(p);
  // The star turns once in 7 seconds. Its beams stand at an angle to that, so they swing around like a lighthouse.
  float a = time * .9, tilt = .62; float3 beam = float3(sin(tilt) * cos(a), cos(tilt), sin(tilt) * sin(a)); beam.xy = turn(beam.xy, .5); beam.yz = turn(beam.yz, .35);
  float2 d = beam.xy; float flat = length(d); d /= max(flat, .001); float along = dot(p, d), side = abs(d.x * p.y - d.y * p.x), facing = beam.z * sign(along);
  float wide = .012 + abs(along) * .105, gas = .72 + .5 * cloud(float2(abs(along) * 5 - time * 1.6, side * 9 + sign(along) * 20));
  float light = exp(-side * side / (wide * wide)) * exp(-abs(along) * 1.25) * (.5 + .5 * facing) * smoothstep(0, .1, abs(along)) * gas; light += exp(-side * side / (wide * wide * .06)) * exp(-abs(along) * 2.2) * (.35 + .35 * facing);
  // The glowing remains of the star: threads outside, a cool light inside, both drifting outwards very slowly.
  float2 q = turn(p, -.35) * float2(1, 1.35); float rr = length(q), w = cloud(q * 3.1 + 11 + time * .012), v = cloud(q * 2.3 + 40 - time * .009); float thread = 1 - abs(2 * cloud(q * 4.6 + float2(w, v) * 2.4) - 1); thread = pow(saturate(thread), 7) * smoothstep(.12, .5, rr) * smoothstep(1.25, .5, rr + v * .35);
  float haze = exp(-rr * 2.7) * (.45 + .9 * w) + exp(-rr * 1.1) * .16 * v;
  // Rings of light run outwards in the plane the star turns in.
  float2 e = turn(p, .5); e.y /= .34; float ring = length(e), wave = sin(ring * 21 - time * 2.7) * .5 + .5; wave = pow(wave, 9) * smoothstep(.10, .3, ring) * exp(-ring * 2.3) * (.5 + w);
  float2 far = px + look * .04; float3 c = stars(far, 15, .84) + stars(far + 3.7, 33, .86) * .55;
  c += float3(.02, .055, .075) * cloud(far * 1.6 + 5) + thread * lerp(float3(1, .32, .24), float3(1, .62, .36), v) * .62 + haze * float3(.09, .52, .56) + wave * float3(.35, .95, .82) * .6;
  c += light * float3(.52, 1, .87) * 1.7; float beat = pow(saturate(abs(beam.z)), 5);
  c += float3(.8, 1, .97) * (.0016 / (r * r + .00035)) * (.55 + .9 * beat) + float3(.3, .9, .8) * exp(-r * 9) * (.35 + .8 * beat + flash);
  c += flash * float3(.45, 1, .88) * exp(-r * 2) * .9; return float4((1 - exp(-c * 1.15)) * dim, 1);
}
