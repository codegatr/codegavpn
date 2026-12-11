<?php
declare(strict_types=1);

use PHPMailer\PHPMailer\PHPMailer;

ini_set('display_errors', '0');
header('Cache-Control: no-store');

function finish(int $status): never
{
    http_response_code($status);
    exit;
}

function privateDirectory(): ?string
{
    $root = realpath($_SERVER['DOCUMENT_ROOT'] ?? '') ?: __DIR__;
    $override = getenv('CODEGA_FEEDBACK_PRIVATE_DIR');
    if (is_string($override) && $override !== '') {
        $locations = [$override];
    } else {
        $locations = [dirname($root) . '/codega-feedback-private'];
        if (preg_match('~^(/home/[^/]+)/domains/~', __DIR__, $match)) {
            $locations[] = $match[1] . '/codega-feedback-private';
        }
    }
    foreach ($locations as $path) {
        $directory = realpath($path);
        if ($directory === false || strcasecmp($directory, $root) === 0 ||
            strncasecmp($directory, $root . DIRECTORY_SEPARATOR, strlen($root . DIRECTORY_SEPARATOR)) === 0 ||
            preg_match('~(?:^|/)(?:public_html|private_html)(?:/|$)~i', str_replace('\\', '/', $directory))) {
            continue;
        }

        $config = $directory . DIRECTORY_SEPARATOR . 'config.php';
        if (realpath($config) === $config && is_readable($config)) {
            return $directory;
        }
    }
    return null;
}

function claimMailSlot(string $directory, string $address): bool
{
    $file = fopen($directory . '/rate-limit.json', 'c+');
    if ($file === false) {
        throw new RuntimeException('Rate limit unavailable');
    }
    try {
        if (!flock($file, LOCK_EX)) {
            throw new RuntimeException('Rate limit lock unavailable');
        }
        $now = time();
        $data = stream_get_contents($file, 65537);
        if ($data === false || strlen($data) > 65536) {
            throw new RuntimeException('Rate limit unavailable');
        }
        $state = $data === '' ? [] : json_decode($data, true, 8, JSON_THROW_ON_ERROR);
        if (($state['until'] ?? 0) <= $now) {
            $state = ['until' => $now + 3600, 'total' => 0, 'addresses' => []];
        }
        $key = hash('sha256', $address);
        $perAddress = $state['addresses'][$key] ?? null;
        if (($perAddress['until'] ?? 0) <= $now) {
            $perAddress = ['until' => $now + 600, 'count' => 0];
        }
        if ($state['total'] >= 45 || $perAddress['count'] >= 6) {
            return false;
        }
        $state['total']++;
        $perAddress['count']++;
        $state['addresses'][$key] = $perAddress;
        $encoded = json_encode($state, JSON_THROW_ON_ERROR);
        rewind($file);
        if (!ftruncate($file, 0) || fwrite($file, $encoded) !== strlen($encoded) || !fflush($file)) {
            throw new RuntimeException('Rate limit write failed');
        }
        return true;
    } finally {
        fclose($file);
    }
}

if (!in_array(strtolower((string)($_SERVER['HTTPS'] ?? '')), ['on', '1'], true)) {
    finish(403);
}

$method = $_SERVER['REQUEST_METHOD'] ?? '';
$readiness = $method === 'GET' && ($_GET['status'] ?? '') === '1';
if ($method !== 'POST' && !$readiness) {
    header('Allow: GET, POST');
    finish(405);
}

try {
    $directory = privateDirectory();
    if ($directory === null) {
        finish(503);
    }
    $config = require $directory . '/config.php';
    $sender = $config['sender'] ?? '';
    $recipient = $config['recipient'] ?? '';
    $password = str_replace(' ', '', trim($config['app_password'] ?? ''));
    if (!filter_var($sender, FILTER_VALIDATE_EMAIL) || !filter_var($recipient, FILTER_VALIDATE_EMAIL) ||
        strlen($password) !== 16 || !extension_loaded('openssl') ||
        !is_readable($directory . '/lib/PHPMailer.php') || !is_writable($directory)) {
        finish(503);
    }
    if ($readiness) {
        finish(204);
    }
    if (strtolower(trim(explode(';', $_SERVER['CONTENT_TYPE'] ?? '')[0])) !== 'application/json') {
        finish(415);
    }
    $body = file_get_contents('php://input', false, null, 0, 24577);
    if ($body === false || strlen($body) > 24576) {
        finish(413);
    }
    try {
        $data = json_decode($body, true, 8, JSON_THROW_ON_ERROR);
    } catch (JsonException) {
        finish(400);
    }

    $labels = ['connection' => 'Bağlantı', 'update' => 'Güncelleme', 'suggestion' => 'Öneri', 'other' => 'Diğer'];
    $key = is_string($data['category'] ?? null) ? $data['category'] : '';
    $label = $labels[$key] ?? null;
    $message = is_string($data['message'] ?? null) ? trim($data['message']) : '';
    $version = $data['version'] ?? null;
    if ($label === null || !preg_match('/\A.{10,2000}\z/us', $message) ||
        preg_match('/[\x00-\x08\x0b\x0c\x0e-\x1f\x7f]/', $message) ||
        !is_string($version) || strlen($version) > 42 ||
        !preg_match('/\A[0-9]{1,9}\.[0-9]{1,9}\.[0-9]{1,9}(?:-preview\.[0-9]{1,9})?\z/', $version)) {
        finish(400);
    }
    if (!claimMailSlot($directory, $_SERVER['REMOTE_ADDR'] ?? 'unknown')) {
        finish(429);
    }
    require_once $directory . '/lib/Exception.php';
    require_once $directory . '/lib/PHPMailer.php';
    require_once $directory . '/lib/SMTP.php';
    $mail = new PHPMailer(true);
    $mail->isSMTP();
    $mail->Host = 'smtp.gmail.com';
    $mail->Port = 587;
    $mail->SMTPAuth = true;
    $mail->SMTPSecure = PHPMailer::ENCRYPTION_STARTTLS;
    $mail->Timeout = 12;
    $mail->Username = $sender;
    $mail->Password = $password;
    $mail->CharSet = PHPMailer::CHARSET_UTF8;
    $mail->setFrom($sender, 'CODEGA VPN');
    $mail->addAddress($recipient);
    $mail->Subject = 'CODEGA VPN geri bildirimi · ' . $label;
    $mail->Body = "Kategori: $label\nSürüm: $version\n\n$message";
    $mail->send();
    finish(204);
} catch (PHPMailer\PHPMailer\Exception $error) {
    error_log('CODEGA feedback: SMTP delivery failed.');
    finish(502);
} catch (Throwable $error) {
    error_log('CODEGA feedback: service unavailable.');
    finish(503);
}
