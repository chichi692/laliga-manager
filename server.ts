import { createServer } from 'node:http';
import { readFile } from 'node:fs/promises';
import { existsSync } from 'node:fs';
import { stripTypeScriptTypes } from 'node:module';
import { extname, resolve, sep } from 'node:path';
import { spawn } from 'node:child_process';

/**
 * 零依赖开发服务器。
 *
 * 它能直接把 src/ 和 web/ 下的 .ts 文件转成浏览器可执行的 JS，
 * 所以不需要打包器、不需要 npm install，改完刷新页面就生效。
 *
 *   node server.ts
 */

const ROOT = process.cwd();
const START_PORT = Number(process.env.PORT ?? 5173);

const MIME: Record<string, string> = {
  '.html': 'text/html; charset=utf-8',
  '.css': 'text/css; charset=utf-8',
  '.js': 'text/javascript; charset=utf-8',
  '.ts': 'text/javascript; charset=utf-8',
  '.json': 'application/json; charset=utf-8',
  '.svg': 'image/svg+xml',
  '.png': 'image/png',
  '.jpg': 'image/jpeg',
  '.ico': 'image/x-icon',
  '.woff2': 'font/woff2',
};

const server = createServer(async (request, response) => {
  try {
    const url = new URL(request.url ?? '/', `http://${request.headers.host ?? 'localhost'}`);
    let pathname = decodeURIComponent(url.pathname);
    if (pathname === '/') pathname = '/web/index.html';

    const filePath = resolve(ROOT, `.${pathname}`);
    if (filePath !== ROOT && !filePath.startsWith(ROOT + sep)) {
      response.writeHead(403, { 'Content-Type': 'text/plain; charset=utf-8' });
      response.end('禁止访问');
      return;
    }

    const extension = extname(filePath).toLowerCase();
    let payload = await readFile(filePath);

    if (extension === '.ts') {
      const source = payload.toString('utf8');
      const compiled = stripTypeScriptTypes(source, { mode: 'transform' });
      payload = Buffer.from(compiled, 'utf8');
    }

    response.writeHead(200, {
      'Content-Type': MIME[extension] ?? 'application/octet-stream',
      'Cache-Control': 'no-store',
    });
    response.end(payload);
  } catch (error) {
    const code = (error as NodeJS.ErrnoException).code;
    if (code === 'ENOENT' || code === 'EISDIR') {
      response.writeHead(404, { 'Content-Type': 'text/plain; charset=utf-8' });
      response.end('404');
      return;
    }
    console.error(error);
    response.writeHead(500, { 'Content-Type': 'text/plain; charset=utf-8' });
    response.end(`500: ${(error as Error).message}`);
  }
});

/** 启动后自动打开浏览器；设置 NO_OPEN=1 可关闭。
 *  APP=1 时优先用 Edge/Chrome 的 --app 模式，打开无地址栏的应用窗口。 */
function openBrowser(url: string): void {
  if (process.env.NO_OPEN === '1') return;
  try {
    if (process.platform === 'win32') {
      if (process.env.APP === '1') {
        const candidates = [
          'C:\\Program Files (x86)\\Microsoft\\Edge\\Application\\msedge.exe',
          'C:\\Program Files\\Microsoft\\Edge\\Application\\msedge.exe',
          'C:\\Program Files\\Google\\Chrome\\Application\\chrome.exe',
          'C:\\Program Files (x86)\\Google\\Chrome\\Application\\chrome.exe',
        ];
        const browser = candidates.find((candidate) => existsSync(candidate));
        if (browser) {
          const child = spawn(
            browser,
            [`--app=${url}`, '--window-size=1280,860', '--window-position=80,40'],
            { detached: true, stdio: 'ignore' },
          );
          child.unref();
          return;
        }
      }
      const child = spawn('cmd', ['/c', 'start', '', url], {
        detached: true,
        stdio: 'ignore',
      });
      child.unref();
      return;
    }

    const command =
      process.platform === 'darwin' ? ['open', [url]] : ['xdg-open', [url]];
    const child = spawn(command[0] as string, command[1] as string[], {
      detached: true,
      stdio: 'ignore',
    });
    child.unref();
  } catch {
    // 打不开浏览器不影响服务器本身
  }
}

function listen(port: number, attemptsLeft = 10): void {
  server.once('error', (error: NodeJS.ErrnoException) => {
    if (error.code === 'EADDRINUSE' && attemptsLeft > 0) {
      listen(port + 1, attemptsLeft - 1);
      return;
    }
    console.error(error);
    process.exit(1);
  });

  server.listen(port, '127.0.0.1', () => {
    const url = `http://localhost:${port}`;
    console.log(`\n  五大联赛经理已启动： ${url}`);
    console.log('  关闭这个窗口即停止游戏（存档在浏览器里）。\n');
    openBrowser(url);
  });
}

listen(START_PORT);
