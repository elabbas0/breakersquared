#!/usr/bin/perl
# Pull sounds out of an FMOD .assets.bank (the bank sound mod's banks) as 16-bit mono WAVs.
#
#   perl extract_bank_fadpcm.pl <file.assets.bank> <name regex> <out dir> [rename prefix] [rms]
#
# Only the sub-banks stored as FADPCM are decoded here (in bank that is the short one-shots: suspension creaks
# and hits, body knocks). The Vorbis sub-banks (loops, doors, rattles) need a real FSB decoder such as vgmstream.
# With a rename prefix the matches are written as <prefix>_1.wav, _2 ... in name order, levelled to the given RMS
# (default 0.07) with a few milliseconds of fade at each end; without one they keep their own names, untouched.
# Sounds from a mod are placeholders for your own machine: write them to .../Audio/Vehicles/Hauler/Local (git-ignored).
use strict;
use warnings;
use POSIX qw(floor);

my ($file, $pattern, $out, $prefix, $rms) = @ARGV;
die "usage: extract_bank_fadpcm.pl <file.assets.bank> <name regex> <out dir> [rename prefix] [rms]\n" unless defined $out;
$rms = 0.07 unless defined $rms;
open(my $h, '<:raw', $file) or die "$file: $!";
local $/;
my $d = <$h>;
close $h;
mkdir $out unless -d $out;

my @rates = (4000, 8000, 11000, 11025, 16000, 22050, 24000, 32000, 44100, 48000, 96000);
my @coefs = ([0, 0], [60, 0], [122, 60], [115, 52], [98, 55], [0, 0], [0, 0], [0, 0]);
my (@found, $pos);
$pos = 0;
while (($pos = index($d, "FSB5", $pos)) >= 0) {
    my ($ver, $n, $shs, $nts, $ds, $mode) = unpack("V6", substr($d, $pos + 4, 24));
    my $hdr = $ver == 0 ? 64 : 60;
    my $o = $pos + $hdr;
    my @s;
    for my $i (0 .. $n - 1) {
        my ($lo, $hi) = unpack("VV", substr($d, $o, 8));
        $o += 8;
        my $next = $lo & 1;
        my $rate = $rates[($lo >> 1) & 0xF];
        my $ch = (($lo >> 5) & 1) + 1;
        my $off = ((($lo >> 6) | ($hi << 26)) & 0xFFFFFFF) * 16;
        my $samples = ($hi >> 2) & 0x3FFFFFFF;
        while ($next) {
            my $c = unpack("V", substr($d, $o, 4));
            $o += 4;
            $next = $c & 1;
            my $size = ($c >> 1) & 0xFFFFFF;
            my $type = ($c >> 25) & 0x7F;
            $ch = unpack("C", substr($d, $o, 1)) if $type == 1;
            $rate = unpack("V", substr($d, $o, 4)) if $type == 2;
            $o += $size;
        }
        push @s, { rate => $rate, ch => $ch, off => $off, samples => $samples };
    }
    my $names = $pos + $hdr + $shs;
    my $data = $names + $nts;
    for my $i (0 .. $n - 1) {
        $s[$i]{name} = unpack("Z*", substr($d, $names + unpack("V", substr($d, $names + 4 * $i, 4)), 256));
        $s[$i]{start} = $data + $s[$i]{off};
        $s[$i]{end} = $data + ($i < $n - 1 ? $s[$i + 1]{off} : $ds);
        push @found, $s[$i] if $mode == 16 && $s[$i]{name} =~ /$pattern/;
    }
    $pos = $data + $ds;
}
die "nothing matching /$pattern/ in the FADPCM sub-banks of $file\n" unless @found;

# FADPCM: 0x8c-byte frames, one channel each, channels in turn. Per frame: 8 coefficient nibbles, 8 shift nibbles,
# two history samples, then 8 groups of 32 four-bit residuals.
sub decode {
    my ($s) = @_;
    my $ch = $s->{ch};
    my @pcm = map { [] } 1 .. $ch;
    my ($bad, $frames) = (0, 0);
    my (@last, @step);
    for (my $o = $s->{start}, my $c = 0; $o + 0x8c <= $s->{end}; $o += 0x8c, $c = ($c + 1) % $ch) {
        my ($co, $sh, $h1, $h2) = unpack("VVs<s<", substr($d, $o, 12));
        # Each frame opens with the true last sample of the one before; what was decoded must agree to within a few
        # steps of the size it was coded at, or the layout has been misread.
        $bad++ if defined $last[$c] && abs($last[$c] - $h1) > 4 * $step[$c] + 1;
        $frames++;
        for my $i (0 .. 7) {
            my $idx = (($co >> ($i * 4)) & 0xF) % 7;
            my $shift = ($sh >> ($i * 4)) & 0xF;
            my ($c1, $c2) = @{ $coefs[$idx] };
            for my $j (0 .. 3) {
                my $nib = unpack("V", substr($d, $o + 0x0c + 0x10 * $i + 4 * $j, 4));
                for my $k (0 .. 7) {
                    my $v = ($nib >> ($k * 4)) & 0xF;
                    $v -= 16 if $v >= 8;
                    my $x = floor(($v * (2**(6 + $shift)) - $h2 * $c2 + $h1 * $c1) / 64);
                    $x = 32767 if $x > 32767;
                    $x = -32768 if $x < -32768;
                    push @{ $pcm[$c] }, $x;
                    $h2 = $h1;
                    $h1 = $x;
                }
            }
        }
        $last[$c] = $h1;
        $step[$c] = 2**(($sh >> 28) & 0xF);
    }
    my $len = $s->{samples};
    $len = scalar @{ $pcm[0] } if $len > @{ $pcm[0] };
    my @mono;
    for my $i (0 .. $len - 1) {
        my $sum = 0;
        $sum += ($pcm[$_][$i] // 0) for 0 .. $ch - 1;
        push @mono, $sum / $ch / 32768;
    }
    return (\@mono, $bad, $frames);
}

my $take = 0;
for my $s (sort { $a->{name} cmp $b->{name} } @found) {
    my ($x, $bad, $frames) = decode($s);
    my $n = scalar @$x;
    next unless $n;
    my $name = $s->{name};
    if (defined $prefix && length $prefix) {
        $take++;
        $name = "${prefix}_$take";
        my $mean = 0;
        $mean += $_ for @$x;
        $mean /= $n;
        my $sq = 0;
        for (@$x) { $_ -= $mean; $sq += $_ * $_; }
        my $gain = $rms / (sqrt($sq / $n) + 1e-12);
        my $peak = 0;
        for (@$x) { $_ *= $gain; $peak = abs($_) if abs($_) > $peak; }
        if ($peak > 0.97) { $_ *= 0.97 / $peak for @$x; }
        my $fade = int(0.004 * $s->{rate});
        $fade = int($n / 4) if $fade > $n / 4;
        for my $i (0 .. $fade - 1) { $x->[$i] *= $i / $fade; $x->[$n - 1 - $i] *= $i / $fade; }
    }
    my $pcm = pack("s<*", map { my $v = int($_ * 32767); $v > 32767 ? 32767 : $v < -32768 ? -32768 : $v } @$x);
    open(my $w, '>:raw', "$out/$name.wav") or die "$out/$name.wav: $!";
    print $w "RIFF", pack("V", 36 + length $pcm), "WAVEfmt ", pack("VvvVVvv", 16, 1, 1, $s->{rate}, $s->{rate} * 2, 2, 16), "data", pack("V", length $pcm), $pcm;
    close $w;
    printf "  %-22s %5.2f s  %d Hz  <- %s%s\n", $name, $n / $s->{rate}, $s->{rate}, $s->{name}, $bad ? "   ($bad of $frames frames do not join up: decode suspect)" : "";
}
