import numpy as np
from PIL import Image
rng = np.random.default_rng(7)
n = 512
# soft film grain, slightly chromatic
base = rng.normal(128, 22, (n, n)).clip(0,255)
arr = np.stack([base, base + rng.normal(0,2,(n,n)), base + rng.normal(0,2,(n,n))], axis=-1).clip(0,255).astype(np.uint8)
Image.fromarray(arr).save(r'D:\Projects\multiaishell\Marketing\video\assets\grain.png')
print('ok')
