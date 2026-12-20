#!/usr/bin/env node
import { spawn } from 'node:child_process';
import { existsSync, mkdirSync, readFileSync, writeFileSync } from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import { deflateSync } from 'node:zlib';
import { chromium } from '@playwright/test';

const __dirname = path.dirname(fileURLToPath(import.meta.url));
const repoRoot = path.resolve(__dirname, '../../..');
const outputDir = path.resolve(repoRoot, 'screenshots/play');
const configPath = path.join(__dirname, 'playstore.config.json');
const iconSource = path.resolve(repoRoot, 'branding/icon.png');
const logoSource = path.resolve(repoRoot, 'branding/logo.svg');

const featureWidth = 1024;
const featureHeight = 500;
const iconSize = 512;
const tvBannerWidth = 1280;
const tvBannerHeight = 720;

function runCapture() {
  return new Promise((resolve, reject) => {
    const child = spawn(process.execPath, [path.join(__dirname, 'capture.mjs')], {
      cwd: __dirname,
      stdio: 'inherit',
      env: {
        ...process.env,
        K7_SCREENSHOTS_CONFIG: configPath,
      },
    });
    child.on('error', reject);
    child.on('exit', (code) => {
      if (code === 0) {
        resolve();
        return;
      }

      reject(new Error(`capture exited with code ${code}`));
    });
  });
}

function crc32(buffer) {
  let crc = 0xffffffff;
  for (const byte of buffer) {
    crc ^= byte;
    for (let bit = 0; bit < 8; bit++) {
      const mask = -(crc & 1);
      crc = (crc >>> 1) ^ (0xedb88320 & mask);
    }
  }

  return (crc ^ 0xffffffff) >>> 0;
}

function pngChunk(type, data) {
  const length = Buffer.alloc(4);
  length.writeUInt32BE(data.length);
  const typeBuf = Buffer.from(type);
  const crc = Buffer.alloc(4);
  crc.writeUInt32BE(crc32(Buffer.concat([typeBuf, data])));
  return Buffer.concat([length, typeBuf, data, crc]);
}

function encodePng(width, height, pixels, colorType) {
  const channels = colorType === 6 ? 4 : 3;
  const stride = width * channels;
  const raw = Buffer.alloc((stride + 1) * height);
  for (let y = 0; y < height; y++) {
    const dest = y * (stride + 1);
    raw[dest] = 0;
    pixels.copy(raw, dest + 1, y * stride, y * stride + stride);
  }

  const ihdr = Buffer.alloc(13);
  ihdr.writeUInt32BE(width, 0);
  ihdr.writeUInt32BE(height, 4);
  ihdr[8] = 8;
  ihdr[9] = colorType;

  const signature = Buffer.from([137, 80, 78, 71, 13, 10, 26, 10]);
  return Buffer.concat([
    signature,
    pngChunk('IHDR', ihdr),
    pngChunk('IDAT', deflateSync(raw)),
    pngChunk('IEND', Buffer.alloc(0)),
  ]);
}

function pngSize(filePath) {
  const buffer = readFileSync(filePath);
  return {
    width: buffer.readUInt32BE(16),
    height: buffer.readUInt32BE(20),
    colorType: buffer[25],
  };
}

function toDataUrl(filePath, mime) {
  const buffer = readFileSync(filePath);
  return `data:${mime};base64,${buffer.toString('base64')}`;
}

async function readImagePixels(page, dataUrl, width, height) {
  await page.setContent(`<!DOCTYPE html>
<html>
<head>
  <style>
    html, body { margin: 0; width: ${width}px; height: ${height}px; overflow: hidden; background: #0d0907; }
    img { width: ${width}px; height: ${height}px; display: block; }
  </style>
</head>
<body><img id="source" src="${dataUrl}" /></body>
</html>`, { waitUntil: 'load' });

  const bytes = await page.evaluate(async ({ width: targetWidth, height: targetHeight }) => {
    const image = document.querySelector('#source');
    await image.decode();
    const canvas = document.createElement('canvas');
    canvas.width = targetWidth;
    canvas.height = targetHeight;
    const context = canvas.getContext('2d', { willReadFrequently: true });
    context.drawImage(image, 0, 0, targetWidth, targetHeight);
    return Array.from(context.getImageData(0, 0, targetWidth, targetHeight).data);
  }, { width, height });

  return Buffer.from(bytes);
}

function rgbaToRgb(rgba) {
  const rgb = Buffer.alloc((rgba.length / 4) * 3);
  let dest = 0;
  for (let i = 0; i < rgba.length; i += 4) {
    rgb[dest++] = rgba[i];
    rgb[dest++] = rgba[i + 1];
    rgb[dest++] = rgba[i + 2];
  }

  return rgb;
}

async function writeIcon(page) {
  const rgba = await readImagePixels(page, toDataUrl(iconSource, 'image/png'), iconSize, iconSize);
  const out = path.join(outputDir, 'icon.png');
  writeFileSync(out, encodePng(iconSize, iconSize, rgba, 6));
  console.log(`ICON ${out}`);
}

// Feature graphic: the logo beside a TV (home) and a phone (music player) in front of it.
async function writeFeatureGraphic(browser) {
  const tvPath = path.join(outputDir, 'tv-home.png');
  const phonePath = path.join(outputDir, 'phone-music.png');
  for (const source of [tvPath, phonePath]) {
    if (!existsSync(source)) {
      throw new Error(`Missing ${source}. The capture did not complete.`);
    }
  }

  const page = await browser.newPage({
    viewport: { width: featureWidth, height: featureHeight },
    deviceScaleFactor: 1,
  });

  const logo = toDataUrl(logoSource, 'image/svg+xml');
  await page.setContent(`<!DOCTYPE html>
<html>
<head>
  <style>
    html, body { margin: 0; width: ${featureWidth}px; height: ${featureHeight}px; overflow: hidden; }
    body {
      position: relative;
      background:
        radial-gradient(ellipse 60% 85% at 72% 45%, rgba(217, 176, 96, 0.14), transparent 70%),
        #0d0907;
    }
    .logo { position: absolute; left: 64px; top: 168px; width: 300px; height: 164px; }
    .tv {
      position: absolute;
      left: 430px;
      top: 58px;
      width: 544px;
      height: 306px;
      border: 8px solid #1d1814;
      border-radius: 14px;
      overflow: hidden;
      box-shadow: 0 0 0 1px rgba(243, 236, 222, 0.14), 0 30px 60px rgba(0, 0, 0, 0.6);
    }
    .tv::after {
      content: '';
      position: absolute;
      left: 50%;
      bottom: -40px;
      width: 120px;
      height: 6px;
      margin-left: -60px;
      border-radius: 3px;
      background: #1d1814;
    }
    .phone {
      position: absolute;
      left: 384px;
      top: 196px;
      width: 146px;
      height: 260px;
      border: 6px solid #1d1814;
      border-radius: 24px;
      overflow: hidden;
      box-shadow: 0 0 0 1px rgba(243, 236, 222, 0.18), 0 24px 50px rgba(0, 0, 0, 0.7);
    }
    .tv img, .phone img { width: 100%; height: 100%; object-fit: cover; object-position: top; display: block; }
  </style>
</head>
<body>
  <img class="logo" src="${logo}" alt="" />
  <div class="tv"><img src="${toDataUrl(tvPath, 'image/png')}" alt="" /></div>
  <div class="phone"><img src="${toDataUrl(phonePath, 'image/png')}" alt="" /></div>
</body>
</html>`, { waitUntil: 'load' });

  const shot = await page.screenshot({ type: 'png' });
  // Play wants a 24-bit PNG: redraw the shot on a canvas and drop the alpha channel.
  await page.setContent(`<img id="shot" src="data:image/png;base64,${shot.toString('base64')}" />`, { waitUntil: 'load' });
  const rgba = await page.evaluate(({ width, height }) => {
    const canvas = document.createElement('canvas');
    canvas.width = width;
    canvas.height = height;
    const context = canvas.getContext('2d', { willReadFrequently: true });
    context.drawImage(document.getElementById('shot'), 0, 0);
    return Array.from(context.getImageData(0, 0, width, height).data);
  }, { width: featureWidth, height: featureHeight });
  await page.close();

  const out = path.join(outputDir, 'feature-graphic.png');
  writeFileSync(out, encodePng(featureWidth, featureHeight, rgbaToRgb(Buffer.from(rgba)), 2));
  console.log(`FEATURE ${out}`);
}

async function writeTvBanner(browser) {
  const page = await browser.newPage({
    viewport: { width: tvBannerWidth, height: tvBannerHeight },
    deviceScaleFactor: 1,
  });
  const logo = toDataUrl(logoSource, 'image/svg+xml');
  const logoWidth = 512;
  const logoHeight = 280;

  await page.setContent(`<!DOCTYPE html>
<html>
<body style="margin:0">
  <img id="logo" src="${logo}" alt="" />
</body>
</html>`, { waitUntil: 'load' });
  await page.locator('#logo').evaluate((node) => node.decode());

  const rgba = await page.evaluate(({ width, height, logoWidth: markWidth, logoHeight: markHeight }) => {
    const canvas = document.createElement('canvas');
    canvas.width = width;
    canvas.height = height;
    const context = canvas.getContext('2d', { willReadFrequently: true });
    context.fillStyle = '#0d0907';
    context.fillRect(0, 0, width, height);
    const logoNode = document.querySelector('#logo');
    context.drawImage(
      logoNode,
      Math.round((width - markWidth) / 2),
      Math.round((height - markHeight) / 2),
      markWidth,
      markHeight,
    );
    return Array.from(context.getImageData(0, 0, width, height).data);
  }, { width: tvBannerWidth, height: tvBannerHeight, logoWidth, logoHeight });
  await page.close();

  const out = path.join(outputDir, 'tv-banner.png');
  writeFileSync(out, encodePng(tvBannerWidth, tvBannerHeight, rgbaToRgb(Buffer.from(rgba)), 2));
  console.log(`TV BANNER ${out}`);
}

function fontFace(family, weight, file) {
  const fontPath = path.resolve(repoRoot, 'src/Clients/Shared/UI/wwwroot/lib/fonts', file);
  if (!existsSync(fontPath)) {
    return '';
  }

  return `@font-face { font-family: '${family}'; font-weight: ${weight}; src: url('${toDataUrl(fontPath, 'font/woff2')}') format('woff2'); }`;
}

function escapeHtml(text) {
  return text.replace(/&/g, '&amp;').replace(/</g, '&lt;').replace(/>/g, '&gt;');
}

// Store listing screenshots: a caption over the raw capture, one set per locale and form factor.
async function writeListingShots(browser) {
  const { listing } = JSON.parse(readFileSync(configPath, 'utf8'));
  if (!listing) {
    return;
  }

  await writeListingSet(browser, 'phone', listing, listing);
  if (listing.tv) {
    await writeListingSet(browser, 'tv', listing.tv, listing);
  }
}

// Sizes per form factor: the caption block above, the framed device screen below.
const listingLayouts = {
  phone: {
    padTop: 40, captionHeight: 440, captionPad: 80, symbolWidth: 76, symbolHeight: 56, symbolGap: 36,
    titleSize: 72, subtitleSize: 38, subtitleGap: 24,
    screenGap: 56, screenWidth: 800, screenHeight: 1422, radius: 64, border: 14, position: 'top',
  },
  tv: {
    padTop: 36, captionHeight: 260, captionPad: 160, symbolWidth: 54, symbolHeight: 40, symbolGap: 22,
    titleSize: 60, subtitleSize: 30, subtitleGap: 14,
    screenGap: 24, screenWidth: 1280, screenHeight: 720, radius: 22, border: 10, position: 'center',
  },
};

async function writeListingSet(browser, kind, { width, height, shots }, { locales }) {
  const layout = listingLayouts[kind];
  const fonts = [
    fontFace('Epilogue', 900, 'epilogue/files/epilogue-latin-900-normal.woff2'),
    fontFace('Manrope', 500, 'manrope/files/manrope-latin-500-normal.woff2'),
  ].join('\n');
  const symbol = toDataUrl(path.resolve(repoRoot, 'branding/symbol.svg'), 'image/svg+xml');
  const page = await browser.newPage({ viewport: { width, height }, deviceScaleFactor: 1 });

  try {
    for (const [locale, { sourceDir, captions: phoneCaptions, tvCaptions }] of Object.entries(locales)) {
      // TV shots reuse the phone captions unless tvCaptions overrides one.
      const captions = kind === 'tv' ? { ...phoneCaptions, ...tvCaptions } : phoneCaptions;
      const localeOut = path.join(outputDir, 'listing', locale);
      mkdirSync(localeOut, { recursive: true });

      for (const [index, shot] of shots.entries()) {
        const source = path.join(outputDir, sourceDir, `${kind}-${shot}.png`);
        if (!existsSync(source)) {
          console.warn(`MISSING ${path.relative(outputDir, source)} (listing ${locale})`);
          continue;
        }

        const [title, subtitle] = captions[shot];
        await page.setContent(`<!DOCTYPE html>
<html>
<head>
  <style>
    ${fonts}
    html, body { margin: 0; width: ${width}px; height: ${height}px; overflow: hidden; }
    body {
      background: radial-gradient(ellipse 90% 40% at 50% 0%, rgba(217, 176, 96, 0.22), transparent 70%), #0d0907;
      font-family: 'Manrope', 'Helvetica Neue', Arial, sans-serif;
      color: #f3ecde;
      display: flex;
      flex-direction: column;
      align-items: center;
      padding-top: ${layout.padTop}px;
      box-sizing: border-box;
    }
    .caption {
      height: ${layout.captionHeight}px;
      padding: 0 ${layout.captionPad}px;
      display: flex;
      flex-direction: column;
      justify-content: center;
      text-align: center;
    }
    .caption h1, .caption p { text-wrap: balance; }
    .symbol {
      width: ${layout.symbolWidth}px;
      height: ${layout.symbolHeight}px;
      display: block;
      margin: 0 auto ${layout.symbolGap}px;
    }
    h1 {
      margin: 0;
      font-family: 'Epilogue', 'Helvetica Neue', Arial, sans-serif;
      font-weight: 900;
      font-size: ${layout.titleSize}px;
      line-height: 1.08;
      letter-spacing: -0.01em;
    }
    p {
      margin: ${layout.subtitleGap}px 0 0;
      font-size: ${layout.subtitleSize}px;
      line-height: 1.3;
      color: rgba(243, 236, 222, 0.72);
    }
    .screen {
      flex-shrink: 0;
      margin-top: ${layout.screenGap}px;
      width: ${layout.screenWidth}px;
      height: ${layout.screenHeight}px;
      border-radius: ${layout.radius}px;
      border: ${layout.border}px solid #1d1814;
      box-shadow: 0 0 0 2px rgba(243, 236, 222, 0.16), 0 40px 90px rgba(0, 0, 0, 0.6);
      overflow: hidden;
      background: #000;
    }
    .screen img {
      width: 100%;
      height: 100%;
      object-fit: cover;
      object-position: ${layout.position};
      display: block;
    }
  </style>
</head>
<body>
  <div class="caption">
    <img class="symbol" src="${symbol}" alt="" />
    <h1>${escapeHtml(title)}</h1>
    <p>${escapeHtml(subtitle)}</p>
  </div>
  <div class="screen"><img src="${toDataUrl(source, 'image/png')}" alt="" /></div>
</body>
</html>`, { waitUntil: 'load' });
        await page.evaluate(() => document.fonts.ready);

        // JPEG carries no alpha channel, which Google Play rejects on screenshots.
        const out = path.join(localeOut, `${kind}-${String(index + 1).padStart(2, '0')}-${shot}.jpg`);
        await page.screenshot({ path: out, type: 'jpeg', quality: 92 });
        console.log(`LISTING ${locale} ${path.basename(out)}`);
      }
    }
  } finally {
    await page.close();
  }
}

function assertShots(label, files, accept) {
  for (const file of files) {
    const filePath = path.join(outputDir, file);
    if (!existsSync(filePath)) {
      console.warn(`MISSING ${file}`);
      continue;
    }

    const size = pngSize(filePath);
    if (!accept(size)) {
      throw new Error(`${file} is ${size.width}x${size.height} colorType=${size.colorType}`);
    }

    console.log(`${label} ${file} ${size.width}x${size.height} colorType=${size.colorType}`);
  }
}

function assertPlayShots() {
  assertShots('PHONE', [
    'phone-home.png',
    'phone-explore.png',
    'phone-movies.png',
    'phone-movie.png',
    'phone-music.png',
    'phone-series.png',
  ], (size) => size.width >= 320 && size.height <= 3840 && size.height / size.width <= 2);

  assertShots('TV', [
    'tv-home.png',
    'tv-explore.png',
    'tv-movies.png',
    'tv-movie.png',
    'tv-music.png',
    'tv-series.png',
  ], (size) => size.width === 1920 && size.height === 1080 && size.colorType === 2);
}

async function main() {
  mkdirSync(outputDir, { recursive: true });
  if (!existsSync(iconSource)) {
    throw new Error(`Icon not found: ${iconSource}`);
  }

  if (process.argv.includes('--listing-only')) {
    const browser = await chromium.launch({ headless: true });
    try {
      await writeListingShots(browser);
    } finally {
      await browser.close();
    }

    console.log('LISTING DONE');
    return;
  }

  if (process.argv.includes('--feature-only')) {
    const browser = await chromium.launch({ headless: true });
    try {
      await writeFeatureGraphic(browser);
    } finally {
      await browser.close();
    }

    console.log('FEATURE DONE');
    return;
  }

  if (process.argv.includes('--banner-only')) {
    const browser = await chromium.launch({ headless: true });
    try {
      await writeTvBanner(browser);
    } finally {
      await browser.close();
    }

    const bannerOnly = pngSize(path.join(outputDir, 'tv-banner.png'));
    if (bannerOnly.width !== 1280 || bannerOnly.height !== 720 || bannerOnly.colorType !== 2) {
      throw new Error(`tv-banner.png is ${bannerOnly.width}x${bannerOnly.height} colorType=${bannerOnly.colorType}`);
    }

    console.log('TV BANNER DONE');
    return;
  }

  await runCapture();
  assertPlayShots();

  const browser = await chromium.launch({ headless: true });
  try {
    const page = await browser.newPage({
      viewport: { width: iconSize, height: iconSize },
      deviceScaleFactor: 1,
    });
    await writeIcon(page);
    await page.close();
    await writeFeatureGraphic(browser);
    await writeTvBanner(browser);
    await writeListingShots(browser);
  } finally {
    await browser.close();
  }

  const icon = pngSize(path.join(outputDir, 'icon.png'));
  const feature = pngSize(path.join(outputDir, 'feature-graphic.png'));
  if (icon.width !== 512 || icon.height !== 512 || icon.colorType !== 6) {
    throw new Error(`icon.png is ${icon.width}x${icon.height} colorType=${icon.colorType}`);
  }

  if (feature.width !== 1024 || feature.height !== 500 || feature.colorType !== 2) {
    throw new Error(`feature-graphic.png is ${feature.width}x${feature.height} colorType=${feature.colorType}`);
  }

  const banner = pngSize(path.join(outputDir, 'tv-banner.png'));
  if (banner.width !== 1280 || banner.height !== 720 || banner.colorType !== 2) {
    throw new Error(`tv-banner.png is ${banner.width}x${banner.height} colorType=${banner.colorType}`);
  }

  console.log('PLAY DONE');
  console.log(`  ${outputDir}`);
}

main().catch((err) => {
  console.error(err);
  process.exit(1);
});
