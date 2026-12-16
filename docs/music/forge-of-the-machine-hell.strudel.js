// ETERNAL DAMNATION — "Forge of the Machine Hell"
// Original heavy industrial loop for a run. 140 BPM, E phrygian (dark, chromatic).
// Play it: open https://strudel.cc, paste this over the example, press Ctrl+Enter (Ctrl+. stops).

setcps(140 / 60 / 4)

stack(
  // Kick: four on the floor, with a stumble every other bar
  s("<bd*4 [bd*4, ~ ~ ~ [~ bd]]>").bank("RolandTR909").shape(0.35).gain(1.05),

  // Snare on 2 and 4, doubled claps at the end of the bar
  s("~ sd ~ sd").bank("RolandTR909").room(0.25).gain(0.85),
  s("~ cp ~ [cp cp]").bank("RolandTR909").hpf(900).gain(0.45),

  // Driving 16th hats with accents
  s("hh*16").bank("RolandTR909").gain("[0.4 0.18 0.28 0.18]*4").hpf(6000),

  // Anvil clanks: euclidean rimshots, pitched down, echoing round the factory
  s("rim(5,16)").bank("RolandTR909").speed("<0.5 0.45 0.55 0.4>")
    .room(0.6).delay(0.25).delaytime(0.214).delayfeedback(0.35).gain(0.6),

  // Bass: distorted saw riff, filter slowly opening and closing over 8 bars
  note("<[e1 e1 e1 f1] [e1 e1 g1 f1] [e1 e1 e1 bb0] [c2 b1 bb1 f1]>*2")
    .s("sawtooth").lpf(sine.range(300, 1400).slow(8)).lpq(8)
    .shape(0.6).decay(0.18).sustain(0.35).gain(0.55),

  // Power-chord stabs (detuned supersaw, driven hard)
  note("<[e2,b2,e3] [e2,b2,e3] [f2,c3,f3] [g2,d3,g3]>").struct("x ~ x ~ ~ x ~ ~")
    .s("supersaw").lpf(2200).shape(0.7).release(0.25).gain(0.3),

  // Dread choir pad under everything
  note("<[e3,g3,b3] [f3,a3,c4] [e3,g3,b3] [d3,f3,bb3]>").slow(2)
    .s("sawtooth").lpf(900).attack(0.6).release(2).room(0.9).gain(0.16),

  // Machine hiss on the last beat
  s("white").struct("~ ~ ~ x").hpf(3000).decay(0.08).sustain(0).gain(0.22)
)
