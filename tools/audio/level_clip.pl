#!/usr/bin/perl
# Make a library one-shot from a decoded 16-bit WAV: mono, leading silence trimmed, levelled, faded at both ends.
#   perl level_clip.pl <in.wav> <out.wav> [rms=0.07]
use strict; use warnings;
my ($in, $out, $rms, $loop) = @ARGV; $rms = 0.07 unless defined $rms;       # 4th argument "loop": keep the ends as they are
open(my $f, '<:raw', $in) or die "$in: $!"; local $/; my $d = <$f>; close $f;
my $ch = unpack("v", substr($d, 22, 2)); my $rate = unpack("V", substr($d, 24, 4));
my $p = index($d, "data"); my @s = unpack("s<*", substr($d, $p + 8));
my @x; for (my $i = 0; $i + $ch <= @s; $i += $ch) { my $v = 0; $v += $s[$i + $_] for 0 .. $ch - 1; push @x, $v / $ch / 32768; }
my $peak = 0; for (@x) { $peak = abs($_) if abs($_) > $peak } die "$in is silent\n" unless $peak > 0;
my $start = 0; if ($loop) { $start = 0; } else { $start++ while $start < $#x && abs($x[$start]) < 0.02 * $peak;      # so the sound lands on the event
$start = $start > int(0.003 * $rate) ? $start - int(0.003 * $rate) : 0; }
my $end = $#x; if (!$loop) { $end-- while $end > $start && abs($x[$end]) < 0.004 * $peak; }
@x = @x[$start .. $end]; my $n = @x;
my $sq = 0; $sq += $_ * $_ for @x; my $g = $rms / (sqrt($sq / $n) + 1e-12);
$g = 0.97 / $peak if $peak * $g > 0.97;
my $fi = int(0.003 * $rate); my $fo = int(0.03 * $rate); if ($loop) { $fi = 0; $fo = 0; } $fi = int($n / 4) if $fi > $n / 4; $fo = int($n / 4) if $fo > $n / 4;
for my $i (0 .. $n - 1) { my $w = 1; $w = $i / $fi if $fi && $i < $fi; $w *= ($n - 1 - $i) / $fo if $fo && $n - 1 - $i < $fo; $x[$i] *= $g * $w; }
my $pcm = pack("s<*", map { int($_ * 32767) } @x);
open(my $w, '>:raw', $out) or die "$out: $!";
print $w "RIFF", pack("V", 36 + length $pcm), "WAVEfmt ", pack("VvvVVvv", 16, 1, 1, $rate, $rate * 2, 2, 16), "data", pack("V", length $pcm), $pcm; close $w;
printf "  %s  %.2f s\n", $out, $n / $rate;
