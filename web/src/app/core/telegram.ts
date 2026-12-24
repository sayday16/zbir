import { DOCUMENT, Injectable, inject, signal } from '@angular/core';

type EventData = Record<string, unknown>;

interface TelegramWindow extends Window {
  TelegramWebviewProxy?: { postEvent(type: string, data: string): void };
  Telegram?: { WebView?: { receiveEvent(type: string, data: unknown): void } };
}

const THEME_COLORS = [
  'bg_color',
  'secondary_bg_color',
  'section_bg_color',
  'text_color',
  'hint_color',
  'button_color',
  'button_text_color',
  'destructive_text_color'
];

@Injectable({ providedIn: 'root' })
export class Telegram {
  private readonly document = inject(DOCUMENT);
  private readonly window = this.document.defaultView as TelegramWindow;
  private readonly launch = new URLSearchParams(this.window.location.hash.slice(1));

  readonly initData = this.launch.get('tgWebAppData') ?? '';
  readonly userId = readUserId(this.initData);
  readonly backPresses = signal(0);

  start(): void {
    this.window.Telegram = {
      ...this.window.Telegram,
      WebView: { receiveEvent: (type, data) => this.receive(type, data) }
    };
    this.window.addEventListener('message', event => {
      if (event.source === this.window.parent && this.window.parent !== this.window) {
        this.receiveMessage(event.data);
      }
    });
    this.applyTheme(parseObject(this.launch.get('tgWebAppThemeParams')));
    this.post('web_app_ready');
    this.post('web_app_expand');
    this.post('web_app_setup_swipe_behavior', { allow_vertical_swipe: false });
  }

  showBackButton(isVisible: boolean): void {
    this.post('web_app_setup_back_button', { is_visible: isVisible });
  }

  confirmClosing(isNeeded: boolean): void {
    this.post('web_app_setup_closing_behavior', { need_confirmation: isNeeded });
  }

  tap(): void {
    this.post('web_app_trigger_haptic_feedback', { type: 'impact', impact_style: 'medium' });
  }

  alarm(): void {
    this.post('web_app_trigger_haptic_feedback', { type: 'notification', notification_type: 'warning' });
    this.window.navigator.vibrate?.([300, 150, 300]);
  }

  private post(type: string, data: EventData = {}): void {
    if (this.window.TelegramWebviewProxy) {
      this.window.TelegramWebviewProxy.postEvent(type, JSON.stringify(data));
    } else if (this.window.parent !== this.window) {
      this.window.parent.postMessage(JSON.stringify({ eventType: type, eventData: data }), 'https://web.telegram.org');
    }
  }

  private receiveMessage(message: unknown): void {
    const { eventType, eventData } = parseObject(message);

    if (typeof eventType === 'string') {
      this.receive(eventType, eventData);
    }
  }

  private receive(type: string, data: unknown): void {
    if (type === 'back_button_pressed') {
      this.backPresses.update(count => count + 1);
    } else if (type === 'theme_changed') {
      this.applyTheme(parseObject(parseObject(data)['theme_params']));
    }
  }

  private applyTheme(theme: EventData): void {
    const style = this.document.documentElement.style;

    for (const name of THEME_COLORS) {
      const color = theme[name];

      if (typeof color === 'string' && /^#[0-9a-f]{6}$/i.test(color)) {
        style.setProperty(`--${name.replaceAll('_', '-')}`, color);

        if (name === 'bg_color') {
          style.colorScheme = isDark(color) ? 'dark' : 'light';
        }
      }
    }
  }
}

function readUserId(initData: string): string | null {
  const id = parseObject(new URLSearchParams(initData).get('user'))['id'];

  return typeof id === 'number' ? `${id}` : null;
}

function parseObject(value: unknown): EventData {
  try {
    const parsed: unknown = typeof value === 'string' ? JSON.parse(value) : value;

    return typeof parsed === 'object' && parsed !== null ? (parsed as EventData) : {};
  } catch {
    return {};
  }
}

function isDark(color: string): boolean {
  const [red, green, blue] = [1, 3, 5].map(start => parseInt(color.slice(start, start + 2), 16));

  return red! * 0.299 + green! * 0.587 + blue! * 0.114 < 128;
}
