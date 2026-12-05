"""Compare capture pairs: mean and worst absolute pixel difference (0-255), and write an amplified difference image.
  python Tools/devloop/capture_diff.py before.png after.png [--out diff.png]
Used by look-preserving work: an unintended visible difference is a failure, so the number goes in the ledger."""
import argparse
import numpy as np
from PIL import Image

parser = argparse.ArgumentParser()
parser.add_argument("before")
parser.add_argument("after")
parser.add_argument("--out")
arguments = parser.parse_args()
before = np.asarray(Image.open(arguments.before).convert("RGB"), dtype=np.int16)
after = np.asarray(Image.open(arguments.after).convert("RGB"), dtype=np.int16)
if before.shape != after.shape:
    raise SystemExit("sizes differ: %s vs %s" % (before.shape, after.shape))
difference = np.abs(before - after)
share_over_eight = float((difference.max(axis=2) > 8).mean()) * 100.0
print("mean %.3f  p99 %.1f  worst %d  pixels over 8/255: %.2f%%" % (difference.mean(), np.percentile(difference, 99), difference.max(), share_over_eight))
if arguments.out:
    Image.fromarray(np.clip(difference * 8, 0, 255).astype(np.uint8)).save(arguments.out)
