const form = document.getElementById('login');
const error = document.getElementById('error');

form.addEventListener('submit', async event => {
  event.preventDefault();
  error.textContent = '';
  const response = await fetch('/login', {
    method: 'POST',
    headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify({ password: document.getElementById('password').value }),
  });
  if (response.ok) {
    location.href = '/';
    return;
  }

  error.textContent = response.status === 429
    ? 'Zu viele Versuche. Bitte fünf Minuten warten.'
    : 'Das Passwort stimmt nicht.';
});
